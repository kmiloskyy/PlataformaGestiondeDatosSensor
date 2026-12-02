# Puente Bluetooth de Perseo

Programa de consola (.NET, solo Windows) que lee los Polar H10 y Verity Sense **ya emparejados en Windows** y envía los datos **en bruto** a la API de `backend/`.
No promedia, no estima y no corrige nada: eso se hace en el backend. Explicación completa en [`../docs/DOCUMENTACION_SISTEMA.md`](../docs/DOCUMENTACION_SISTEMA.md).

```
dotnet build -c Release -o bin
.\bin\puente-polar.exe [url] [nombre]      # por defecto http://localhost:3000 y "Polar"
```

El puente busca cada cinco segundos dispositivos BLE emparejados cuyo nombre contiene el filtro indicado. Usa el filtro predeterminado `Polar` para detectar tanto el Verity Sense como el H10. Puedes emparejar más sensores con el puente abierto. Cada uno aparece en **Sensores** cuando el puente abre su servicio de frecuencia cardíaca y lo registra en la API.

En la web, asigna cada sensor a un sujeto de estudio y, si corresponde, indica su ubicación en **Sensores**. En **Grabación en vivo**, selecciona las señales de cada equipo por separado. El puente informa las señales disponibles por MAC y cada Polar recibe su propia configuración. Si un dispositivo se desconecta, las demás conexiones continúan.

Si Windows bloquea el acceso a las señales avanzadas (PMD), el puente conserva la frecuencia cardíaca y reintenta abrir ese servicio. Los avisos se muestran por sensor en **Puente Bluetooth** y **Grabación en vivo**.

Si un H10 se conecta por frecuencia cardíaca y Windows no encuentra su servicio de acelerómetro, comprueba si Polar Flow ofrece una actualización de firmware. Después de actualizarlo, vuelve a emparejar el H10 en Windows. Mientras tanto puedes grabar la frecuencia cardíaca y los intervalos RR.
