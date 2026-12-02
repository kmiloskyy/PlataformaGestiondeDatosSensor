// Puente: lee los Polar emparejados en Windows por BLE y envía los datos a la API.
//  - Frecuencia cardiaca (+ intervalos RR): servicio estandar Heart Rate (0x180D / 0x2A37)
//  - Acelerometro, giroscopio, magnetometro, PPG y PPI: servicio PMD de Polar (formato segun polar-ble-sdk)
// Que datos se miden lo elige la pagina al iniciar la sesion; el puente consulta al servidor cada segundo.
// El puente SOLO recolecta y reenvia datos en bruto: no promedia, no estima, no corrige (eso se hace en el backend).
// Uso: puente-polar.exe [url] [nombre]      (por defecto http://localhost:3000 y "Polar")
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

string baseUrl = (args.FirstOrDefault(a => a.StartsWith("http")) ?? "http://localhost:3000").TrimEnd('/');
string filtro = args.FirstOrDefault(a => !a.StartsWith("http")) ?? "Polar";
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

string selector = BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);
var trabajadores = new Dictionary<string, (CancellationTokenSource detener, Task tarea)>();
Console.WriteLine($"Puente Bluetooth de Perseo. Buscando sensores emparejados con nombre '*{filtro}*'. Ctrl+C para salir.");

while (true) {
  DeviceInformationCollection emparejados;
  try { emparejados = await DeviceInformation.FindAllAsync(selector); }
  catch (Exception e) {
    Console.WriteLine($"Windows no pudo enumerar los sensores emparejados: {e.Message}. Reintentando...");
    await Task.Delay(5000);
    continue;
  }
  var sensores = emparejados.Where(d => d.Name.Contains(filtro, StringComparison.OrdinalIgnoreCase))
    .DistinctBy(d => d.Id).ToDictionary(d => d.Id);

  foreach (var (id, trabajador) in trabajadores.ToArray()) {
    if (!sensores.ContainsKey(id)) trabajador.detener.Cancel();
    if (!trabajador.tarea.IsCompleted) continue;
    await trabajador.tarea;
    trabajador.detener.Dispose();
    trabajadores.Remove(id);
  }
  foreach (var (id, sensor) in sensores) {
    if (trabajadores.ContainsKey(id)) continue;
    Console.WriteLine($"Detectado: {sensor.Name}.");
    var detener = new CancellationTokenSource();
    trabajadores.Add(id, (detener, EscucharSensor(sensor, detener.Token)));
  }
  await Task.Delay(5000);
}

async Task EscucharSensor(DeviceInformation info, CancellationToken token) {
  try {
    while (!token.IsCancellationRequested) {
      try { await Capturar(info, baseUrl, http, token); }
      catch (Exception e) {
        if (token.IsCancellationRequested) return;
        Console.WriteLine($"[{info.Name}] {e.Message} Reintentando...");
      }
      await Task.Delay(5000, token);
    }
  } catch (OperationCanceledException) when (token.IsCancellationRequested) {
    // Desemparejar un sensor detiene su conexión sin interrumpir las demás.
  }
}

static async Task Capturar(DeviceInformation info, string baseUrl, HttpClient http, CancellationToken cancelacionSensor) {
  const string PMD = "fb005c80-02e7-f387-1cad-8acd2d8df0c8";
  const string FC = "0000180d-0000-1000-8000-00805f9b34fb";
  bool esH10 = info.Name.Contains("Polar H10", StringComparison.OrdinalIgnoreCase);
  bool esVeritySense = info.Name.Contains("Polar Sense", StringComparison.OrdinalIgnoreCase) ||
    info.Name.Contains("Polar Verity Sense", StringComparison.OrdinalIgnoreCase);

  // clave de la pagina -> (tipo PMD, nombre del arreglo en el JSON)
  var PMDS = new Dictionary<string, (int tipo, string json)> {
    ["acc"] = (2, "acelerometro"), ["gyro"] = (5, "giroscopio"), ["mag"] = (6, "magnetometro"), ["ppg"] = (1, "ppg"), ["ppi"] = (3, "ppi") };
  var TIPOS = PMDS.ToDictionary(k => k.Value.tipo, k => k.Key);
  string[] datosDisponibles = ["fc"];

  object lk = new();
  var pend = PMDS.Keys.ToDictionary(k => k, _ => new List<Dictionary<string, object>>());
  var hrPend = new List<byte[]>();
  double? offsetMs = null;                       // reloj PC - reloj del sensor (se fija con el primer paquete de la sesion)
  var prevNs = new Dictionary<int, ulong>();
  var factor = new Dictionary<int, double>();
  var rate = new Dictionary<int, double>();
  var activos = new HashSet<string>();           // flujos PMD en marcha
  var avisados = new HashSet<string>();
  var esperas = new ConcurrentDictionary<string, TaskCompletionSource<byte[]>>();
  bool midiendo = false; string sesionId = null; string[] seleccion = Array.Empty<string>();

  static byte[] Leer(IBuffer buf) { using var r = DataReader.FromBuffer(buf); var b = new byte[buf.Length]; r.ReadBytes(b); return b; }
  static string Iso(double ms) => DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(ms)).UtcDateTime.ToString("o");
  void Avisar(string clave, string msg) { if (avisados.Add(clave + msg)) Console.WriteLine($"AVISO [{clave}]: {msg}"); }

  // ------------------------------------------------------------------ conexion BLE
  using var dev = await BluetoothLEDevice.FromIdAsync(info.Id);
  if (dev == null) throw new IOException("Windows no pudo abrir el sensor Bluetooth.");
  string direccion = dev.BluetoothAddress.ToString("X12");
  string mac = string.Join(":", Enumerable.Range(0, 6).Select(i => direccion.Substring(i * 2, 2)));
  Console.WriteLine($"Conectando a {info.Name} ({mac})...");
  async Task<GattDeviceService> BuscarServicio(string uuid) {
    var resultado = await dev.GetGattServicesForUuidAsync(Guid.Parse(uuid), BluetoothCacheMode.Uncached);
    if (resultado.Status != GattCommunicationStatus.Success)
      throw new IOException($"servicio {uuid}: {resultado.Status}");
    foreach (var adicional in resultado.Services.Skip(1)) adicional.Dispose();
    return resultado.Services.FirstOrDefault();
  }

  static GattCharacteristic BuscarCaracteristica(GattCharacteristicsResult resultado, string uuid) {
    if (resultado.Status != GattCommunicationStatus.Success)
      throw new IOException($"características Bluetooth: {resultado.Status}");
    var id = Guid.Parse(uuid);
    return resultado.Characteristics.FirstOrDefault(c => c.Uuid == id)
      ?? throw new IOException($"característica {uuid} no encontrada");
  }

  using var enlace = await GattSession.FromDeviceIdAsync(dev.BluetoothDeviceId);
  if (enlace?.CanMaintainConnection == true) enlace.MaintainConnection = true;
  using var servicioFc = await BuscarServicio(FC) ?? throw new IOException("No se encontró el servicio de frecuencia cardíaca.");
  var fc = await servicioFc.GetCharacteristicsForUuidAsync(Guid.Parse("00002a37-0000-1000-8000-00805f9b34fb"), BluetoothCacheMode.Uncached);
  var hrChr = BuscarCaracteristica(fc, "00002a37-0000-1000-8000-00805f9b34fb");
  GattDeviceService servicioPmd = null;
  GattCharacteristic ctrl = null, data = null;

  // ------------------------------------------------------------------ protocolo PMD
  static long Firmado(byte[] b, int o, int n) {
    long v = 0; for (int i = 0; i < n; i++) v |= (long)b[o + i] << (8 * i);
    long signo = 1L << (8 * n - 1); return (v & signo) != 0 ? v - (signo << 1) : v;
  }

  // Trama comprimida: muestra de referencia (ch canales x refBytes) + bloques [ancho_bits][n][deltas empaquetados LSB-first]
  static List<long[]> Delta(byte[] b, int pos, int ch, int refBytes) {
    var res = new List<long[]>();
    if (pos + ch * refBytes > b.Length) return res;
    var prev = new long[ch];
    for (int k = 0; k < ch; k++) prev[k] = Firmado(b, pos + k * refBytes, refBytes);
    pos += ch * refBytes;
    res.Add((long[])prev.Clone());
    while (pos + 2 <= b.Length) {
      int w = b[pos], n = b[pos + 1]; pos += 2;
      int nb = (n * ch * w + 7) / 8; if (pos + nb > b.Length) break;
      int bit = 0;
      for (int m = 0; m < n; m++) {
        for (int k = 0; k < ch; k++) {
          long v = 0;
          for (int j = 0; j < w; j++, bit++) if (((b[pos + bit / 8] >> (bit % 8)) & 1) != 0) v |= 1L << j;
          if (w > 0 && (v & (1L << (w - 1))) != 0) v -= 1L << w;
          prev[k] += v;
        }
        res.Add((long[])prev.Clone());
      }
      pos += nb;
    }
    return res;
  }

  static Dictionary<int, List<long>> Ajustes(byte[] r, int pos) {       // [tipo][n][n valores]
    var d = new Dictionary<int, List<long>>();
    while (pos + 2 <= r.Length) {
      int t = r[pos++], cnt = r[pos++];
      int sz = t switch { 0 => 2, 1 => 2, 2 => 2, 3 => 4, 4 => 1, 5 => 4, 6 => 16, _ => -1 };
      if (sz < 0) break;
      var l = new List<long>();
      for (int k = 0; k < cnt && pos + sz <= r.Length; k++) {
        long v = 0; for (int j = 0; j < Math.Min(sz, 8); j++) v |= (long)r[pos + j] << (8 * j);
        l.Add(v); pos += sz;
      }
      d[t] = l;
    }
    return d;
  }

  async Task<byte[]> Cmd(byte[] c, int timeoutMs = 6000) {
    string clave = $"{c[0]}:{c[1] & 0x3F}";
    var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
    esperas[clave] = tcs;
    try {
      using var w = new DataWriter();
      w.WriteBytes(c);
      var ws = await ctrl.WriteValueAsync(w.DetachBuffer(), GattWriteOption.WriteWithResponse);
      if (ws != GattCommunicationStatus.Success) throw new IOException($"escritura al sensor: {ws}");
      return await tcs.Task.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs));
    } finally {
      esperas.TryRemove(clave, out _);
    }
  }

  static void ComprobarRespuestaPmd(byte[] respuesta, string accion, int longitudMinima = 4) {
    const byte SensorEnCargador = 13; // ERROR_DEVICE_IN_CHARGER en el SDK de Polar
    if (respuesta.Length >= 4 && respuesta[3] == SensorEnCargador)
      throw new InvalidOperationException("El Polar detecta el cargador (código 13). Retíralo del adaptador USB y vuelve a encenderlo.");
    if (respuesta.Length >= 4 && respuesta[3] != 0)
      throw new InvalidOperationException($"El Polar rechazó {accion} (código {respuesta[3]}).");
    if (respuesta.Length < longitudMinima)
      throw new IOException($"Respuesta incompleta del Polar al intentar {accion}.");
  }

  async Task IniciarFlujo(string clave) {
    int t = PMDS[clave].tipo;
    var cmd = new List<byte> { 0x02, (byte)t };
    double fs = 52;
    if (t != 3) {                                                          // PPI no tiene ajustes
      var r = await Cmd(new byte[] { 0x01, (byte)t });
      ComprobarRespuestaPmd(r, "consultar los ajustes de la señal", longitudMinima: 5);
      var st = Ajustes(r, 5);
      foreach (var (id, sz) in new[] { (0, 2), (1, 2), (2, 2), (4, 1) }) {  // frecuencia, resolucion, rango, canales: el maximo disponible
        if (!st.TryGetValue(id, out var vs) || vs.Count == 0) continue;
        long v = vs.Max();
        cmd.Add((byte)id); cmd.Add(1);
        for (int i = 0; i < sz; i++) cmd.Add((byte)(v >> (8 * i)));
        if (id == 0) fs = v;
      }
    }
    var rs = await Cmd(cmd.ToArray());
    ComprobarRespuestaPmd(rs, "iniciar la señal");
    lock (lk) {
      factor[t] = 1.0;
      if (rs.Length > 5) { var p = Ajustes(rs, 5); if (p.TryGetValue(5, out var f) && f.Count > 0) factor[t] = BitConverter.Int32BitsToSingle((int)(uint)f[0]); }
      rate[t] = fs; prevNs.Remove(t); activos.Add(clave);
      Console.WriteLine($"[{info.Name}] {clave}: activo ({(t == 3 ? "por pulso" : fs + " Hz")}, factor {factor[t]})");
    }
  }

  void Procesar(byte[] b) {
    if (b.Length < 10) return;
    int t = b[0] & 0x3F;
    if (!TIPOS.TryGetValue(t, out var clave)) return;
    if (!midiendo || !activos.Contains(clave)) return;
    bool comp = (b[9] & 0x80) != 0; int ft = b[9] & 0x7F;
    double f = factor.TryGetValue(t, out var ff) ? ff : 1.0;
    ulong ns = BitConverter.ToUInt64(b, 1);                   // ns desde 2000-01-01; es el instante de la ULTIMA muestra
    double sensorMs = 946684800000.0 + ns / 1e6;
    offsetMs ??= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - sensorMs;
    double off = offsetMs.Value;

    if (clave == "ppi") {
      if (comp || ft != 0) { Avisar(clave, $"formato PPI no soportado (frame 0x{b[9]:X2})"); return; }
      int n = (b.Length - 10) / 6; var arr = new Dictionary<string, object>[n];
      double tt = ns == 0 ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : sensorMs + off;   // el PPI del Verity Sense suele traer hora 0
      double tFin = tt;
      for (int i = n - 1; i >= 0; i--) {
        int o = 10 + i * 6, fl = b[o + 5], pp = BitConverter.ToUInt16(b, o + 1);
        arr[i] = new() { ["timestamp"] = Iso(tt), ["pp_ms"] = pp, ["error_ms"] = (int)BitConverter.ToUInt16(b, o + 3), ["hr"] = (int)b[o],
          ["contacto_piel"] = (fl >> 1) & 1, ["bloqueado"] = fl & 1, ["sensor_ns"] = ns == 0 ? "0" : ((long)ns - (long)((tFin - tt) * 1e6)).ToString() };
        tt -= pp;
      }
      pend[clave].AddRange(arr);
      return;
    }

    var filas = new List<double[]>();                         // una fila por muestra, ya en su unidad final
    double Esc(double v) => f != 1.0 ? v * f : v;
    switch (clave) {
      case "acc":
        if (comp) { foreach (var m in Delta(b, 10, 3, 2)) filas.Add(m.Select(v => ft == 0 ? v * f * 1000.0 : Esc(v)).ToArray()); }
        else { int sz = ft == 0 ? 1 : ft == 1 ? 2 : 3; for (int p = 10; p + 3 * sz <= b.Length; p += 3 * sz) filas.Add(new[] { (double)Firmado(b, p, sz), Firmado(b, p + sz, sz), Firmado(b, p + 2 * sz, sz) }); }
        break;
      case "gyro":
        if (comp && ft == 0) foreach (var m in Delta(b, 10, 3, 2)) filas.Add(m.Select(v => Esc(v)).ToArray());
        else { Avisar(clave, $"formato de giroscopio no soportado (frame 0x{b[9]:X2})"); return; }
        break;
      case "mag":
        if (comp && ft == 0) foreach (var m in Delta(b, 10, 3, 2)) filas.Add(m.Select(v => Esc(v)).ToArray());
        else if (comp && ft == 1) foreach (var m in Delta(b, 10, 4, 2)) filas.Add(new[] { m[0] * f / 1000.0, m[1] * f / 1000.0, m[2] * f / 1000.0, (double)m[3] });
        else { Avisar(clave, $"formato de magnetometro no soportado (frame 0x{b[9]:X2})"); return; }
        break;
      case "ppg":
        if (comp && ft == 0) foreach (var m in Delta(b, 10, 4, 3)) filas.Add(m.Select(v => Math.Truncate(Esc(v))).ToArray());
        else if (!comp && ft == 0) { for (int p = 10; p + 12 <= b.Length; p += 12) filas.Add(new[] { (double)Firmado(b, p, 3), Firmado(b, p + 3, 3), Firmado(b, p + 6, 3), Firmado(b, p + 9, 3) }); }
        else { Avisar(clave, $"formato de PPG no soportado (frame 0x{b[9]:X2})"); return; }
        break;
    }
    int cnt = filas.Count; if (cnt == 0) return;
    // separacion real entre muestras = tiempo entre paquetes / muestras del paquete (el reloj del sensor no es exactamente la frecuencia nominal)
    double nominal = 1000.0 / (rate.TryGetValue(t, out var rr) && rr > 0 ? rr : 52.0);
    double paso = prevNs.TryGetValue(t, out var pv) && ns > pv ? (ns - pv) / 1e6 / cnt : nominal;
    if (paso < nominal * 0.5 || paso > nominal * 2) paso = nominal;
    prevNs[t] = ns;
    var lista = new List<Dictionary<string, object>>(cnt);
    for (int i = 0; i < cnt; i++) {
      double atras = (cnt - 1 - i) * paso; var v = filas[i];
      var o = new Dictionary<string, object> { ["timestamp"] = Iso(sensorMs + off - atras) };
      if (clave == "ppg") { o["ppg0"] = v[0]; o["ppg1"] = v[1]; o["ppg2"] = v[2]; o["ambiente"] = v[3]; }
      else { o["x"] = v[0]; o["y"] = v[1]; o["z"] = v[2]; if (clave == "mag" && v.Length > 3) o["calibracion"] = v[3]; }
      o["sensor_ns"] = ((long)ns - (long)Math.Round(atras * 1e6)).ToString();
      lista.Add(o);
    }
    pend[clave].AddRange(lista);
  }

  void RecibirFc(GattCharacteristic _, GattValueChangedEventArgs a) {
    var b = Leer(a.CharacteristicValue);
    lock (lk) {
      if (midiendo && seleccion.Contains("fc") && b.Length >= 2 + (b[0] & 1)) hrPend.Add(b);
    }
  }

  void RecibirControl(GattCharacteristic _, GattValueChangedEventArgs a) {
    var b = Leer(a.CharacteristicValue);
    if (b.Length >= 3 && b[0] == 0xF0 && esperas.TryRemove($"{b[1]}:{b[2] & 0x3F}", out var tcs)) tcs.TrySetResult(b);
  }

  void RecibirPmd(GattCharacteristic _, GattValueChangedEventArgs a) {
    try { lock (lk) Procesar(Leer(a.CharacteristicValue)); }
    catch (Exception e) { Console.WriteLine($"[{info.Name}] Error decodificando: {e.Message}"); }
  }
  var st0 = await hrChr.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
  if (st0 != GattCommunicationStatus.Success) throw new IOException($"No se pudo activar la frecuencia cardíaca: {st0}");
  hrChr.ValueChanged += RecibirFc;
  Console.WriteLine($"Conectado a {info.Name} ({mac}). Esperando asignación en la web.");

  var erroresFlujos = new Dictionary<string, string>();
  long proximaRevisionPmd = 0;
  using var detenerEnvio = CancellationTokenSource.CreateLinkedTokenSource(cancelacionSensor);
  var token = detenerEnvio.Token;

  async Task Informar() {
    string cuerpo;
    lock (lk) {
      var lista = activos.ToList();
      if (seleccion.Contains("fc")) lista.Insert(0, "fc");
      cuerpo = JsonSerializer.Serialize(new {
        activos = lista, errores = erroresFlujos, dispositivo = info.Name, direccion_mac = mac,
        id_sesion = sesionId == null ? (long?)null : long.Parse(sesionId)
      });
    }
    try {
      using var r = await http.PostAsync(baseUrl + "/api/puente", new StringContent(cuerpo, Encoding.UTF8, "application/json"), token);
    } catch (HttpRequestException) { }
    catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
  }

  void ReportarError(string clave, string mensaje) {
    lock (lk) {
      if (erroresFlujos.TryGetValue(clave, out var anterior) && anterior == mensaje) return;
      erroresFlujos[clave] = mensaje;
    }
    Console.WriteLine($"[{info.Name}] {clave}: {mensaje}");
  }

  async Task RevisarPmd() {
    if (Environment.TickCount64 < proximaRevisionPmd) return;
    if (ctrl == null) {
      GattDeviceService candidato = null;
      try {
        candidato = await BuscarServicio(PMD);
        if (candidato == null) {
          ReportarError("PMD", esH10
            ? "El acelerómetro no está disponible. Comprueba si hay una actualización del H10 en Polar Flow y vuelve a emparejarlo en Windows. Puedes seguir grabando frecuencia cardíaca e intervalos RR."
            : "Windows no encontró el servicio de señales avanzadas. El puente seguirá reintentando.");
          proximaRevisionPmd = Environment.TickCount64 + 5000;
          return;
        }
        // Las dos características se obtienen de la misma instancia del servicio.
        var caracteristicas = await candidato.GetCharacteristicsAsync(BluetoothCacheMode.Uncached);
        var control = BuscarCaracteristica(caracteristicas, "fb005c81-02e7-f387-1cad-8acd2d8df0c8");
        var lecturas = BuscarCaracteristica(caracteristicas, "fb005c82-02e7-f387-1cad-8acd2d8df0c8");
        var modoControl = control.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Indicate)
          ? GattClientCharacteristicConfigurationDescriptorValue.Indicate
          : GattClientCharacteristicConfigurationDescriptorValue.Notify;
        var respuesta = await control.WriteClientCharacteristicConfigurationDescriptorAsync(modoControl);
        if (respuesta != GattCommunicationStatus.Success) throw new IOException($"canal de control: {respuesta}");
        var notificaciones = await lecturas.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
        if (notificaciones != GattCommunicationStatus.Success) throw new IOException($"canal de datos: {notificaciones}");
        var lectura = await control.ReadValueAsync(BluetoothCacheMode.Uncached);
        byte[] funciones = lectura.Status == GattCommunicationStatus.Success ? Leer(lectura.Value) : [];
        // PMD devuelve 0x0F seguido de una máscara con un bit por tipo de medición.
        int mascara = funciones.Length >= 2 && funciones[0] == 0x0F ? funciones[1] :
          esH10 ? 1 << PMDS["acc"].tipo : esVeritySense ? PMDS.Values.Sum(pmd => 1 << pmd.tipo) : 0;
        datosDisponibles = PMDS.Where(pmd => (!esH10 || pmd.Key == "acc") && (mascara & (1 << pmd.Value.tipo)) != 0)
          .Select(pmd => pmd.Key).Prepend("fc").ToArray();
        control.ValueChanged += RecibirControl;
        lecturas.ValueChanged += RecibirPmd;
        ctrl = control;
        data = lecturas;
        servicioPmd = candidato;
        candidato = null;
        lock (lk) erroresFlujos.Remove("PMD");
        Console.WriteLine($"[{info.Name}] Canales PMD disponibles");
      } catch (Exception e) {
        ReportarError("PMD", $"Windows no pudo abrir las señales avanzadas. Reintentando ({e.Message}).");
      } finally {
        candidato?.Dispose();
      }
    }

    if (ctrl != null && sesionId != null) {
      foreach (var clave in seleccion.Where(PMDS.ContainsKey)) {
        if (activos.Contains(clave)) continue;
        if (!datosDisponibles.Contains(clave)) {
          ReportarError(clave, "Esta señal no está disponible en el sensor.");
          continue;
        }
        try {
          await IniciarFlujo(clave);
          lock (lk) erroresFlujos.Remove(clave);
        } catch (Exception e) { ReportarError(clave, e.Message); }
      }
    }
    proximaRevisionPmd = Environment.TickCount64 + 5000;
  }

  async Task Reconciliar(string sid, string[] sensores) {
    string[] anteriores;
    lock (lk) {
      midiendo = false;
      foreach (var l in pend.Values) l.Clear();
      hrPend.Clear();
      anteriores = activos.ToArray();
      activos.Clear(); offsetMs = null; prevNs.Clear(); avisados.Clear();
      foreach (var clave in PMDS.Keys) erroresFlujos.Remove(clave);
      seleccion = esH10 ? sensores.Where(clave => clave is "fc" or "acc").ToArray() : sensores;
      sesionId = sid;
    }
    if (esH10) {
      foreach (var clave in sensores.Where(clave => PMDS.ContainsKey(clave) && clave != "acc")) {
        ReportarError(clave, "Señal incompatible con el Polar H10.");
      }
    }
    foreach (var c in anteriores) { try { await Cmd(new byte[] { 0x03, (byte)PMDS[c].tipo }); } catch { } }
    if (sid != null) {
      Console.WriteLine($"[{info.Name}] Sesión {sid} iniciada: {string.Join(", ", sensores)}");
      lock (lk) midiendo = true;
      proximaRevisionPmd = 0;
    } else Console.WriteLine($"[{info.Name}] Medición detenida");
    await Informar();
  }

  // Cada dispositivo envía únicamente sus propios búferes y su propio identificador de sesión.
  async Task Enviar() {
    int ciclos = 0;
    while (!token.IsCancellationRequested) {
      await Task.Delay(1000, token);
      if (++ciclos % 3 == 0 && dev.ConnectionStatus == BluetoothConnectionStatus.Connected) await Informar();
      Dictionary<string, object> pkt = null;
      var tomado = new Dictionary<string, List<Dictionary<string, object>>>();
      string idEnviado = null;
      lock (lk) {
        if (midiendo && sesionId != null) {
          idEnviado = sesionId;
          pkt = new() { ["id_sesion"] = long.Parse(sesionId), ["dispositivo"] = info.Name, ["direccion_mac"] = mac, ["timestamp"] = DateTime.UtcNow.ToString("o") };
          if (hrPend.Count > 0) {
            var ult = hrPend[^1]; var rr = new List<int>();
            foreach (var h in hrPend) {
              int i = 1 + ((h[0] & 1) != 0 ? 2 : 1); if ((h[0] & 0x08) != 0) i += 2;
              if ((h[0] & 0x10) != 0) for (; i + 1 < h.Length; i += 2) rr.Add((int)Math.Round(BitConverter.ToUInt16(h, i) / 1024.0 * 1000));
            }
            pkt["frecuencia_cardiaca"] = (ult[0] & 1) != 0 ? BitConverter.ToUInt16(ult, 1) : ult[1];
            pkt["rr_ms"] = rr;
            pkt["fc_crudo"] = Convert.ToHexString(ult);
            hrPend.Clear();
          }
          foreach (var (k, l) in pend) {
            int n = Math.Min(l.Count, 4000);
            if (n == 0) continue;
            tomado[k] = l.GetRange(0, n);
            pkt[PMDS[k].json] = tomado[k];
            l.RemoveRange(0, n);
          }
          if (pkt.Count == 4) pkt = null;
        }
      }
      if (pkt == null) continue;
      try {
        using var r = await http.PostAsync(baseUrl + "/api/telemetria", new StringContent(JsonSerializer.Serialize(pkt), Encoding.UTF8, "application/json"), token);
        if (r.IsSuccessStatusCode) continue;
        Console.WriteLine($"[{info.Name}] El servidor rechazó la telemetría ({(int)r.StatusCode}): {await r.Content.ReadAsStringAsync(token)}");
        if ((int)r.StatusCode < 500) continue;
      } catch (Exception e) when (!token.IsCancellationRequested) {
        Console.WriteLine($"[{info.Name}] Error enviando: {e.Message}");
      }
      lock (lk) {
        if (midiendo && sesionId == idEnviado) {
          foreach (var (k, l) in tomado) {
            pend[k].InsertRange(0, l);
            if (pend[k].Count > 4000) pend[k].RemoveRange(0, pend[k].Count - 4000);
          }
        }
      }
    }
  }

  var envio = Enviar();
  string consulta = baseUrl + "/api/medicion?puente=1&direccion_mac=" + Uri.EscapeDataString(mac) +
    "&dispositivo=" + Uri.EscapeDataString(info.Name);
  try {
    while (!token.IsCancellationRequested) {
      if (dev.ConnectionStatus == BluetoothConnectionStatus.Disconnected) throw new IOException("Se perdió la conexión Bluetooth.");
      try {
        string capacidades = Uri.EscapeDataString(string.Join(',', datosDisponibles));
        using var json = JsonDocument.Parse(await http.GetStringAsync(consulta + "&datos_disponibles=" + capacidades, token));
        var estado = json.RootElement;
        // Un servidor anterior responde con la sesión global. Solo una MAC explícita habilita la captura.
        string sid = estado.GetProperty("midiendo").GetBoolean() &&
          estado.TryGetProperty("direccion_mac", out var asignada) && asignada.GetString() == mac
          ? estado.GetProperty("id_sesion").GetInt64().ToString() : null;
        if (sid != sesionId) {
          var datos = sid != null ? estado.GetProperty("datos").EnumerateArray().Select(x => x.GetString()).ToArray() : Array.Empty<string>();
          await Reconciliar(sid, datos);
        }
      } catch (HttpRequestException e) { Console.WriteLine($"[{info.Name}] Sin conexión con la API: {e.Message}"); }
      catch (TaskCanceledException) when (!token.IsCancellationRequested) { Console.WriteLine($"[{info.Name}] La API no respondió a tiempo."); }
      await RevisarPmd();
      await Task.Delay(1000, token);
    }
  } finally {
    detenerEnvio.Cancel();
    try { await envio; } catch (OperationCanceledException) { }
    finally {
      hrChr.ValueChanged -= RecibirFc;
      if (ctrl != null) ctrl.ValueChanged -= RecibirControl;
      if (data != null) data.ValueChanged -= RecibirPmd;
      servicioPmd?.Dispose();
    }
  }
}
