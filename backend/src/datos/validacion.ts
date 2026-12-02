/**
 * Validación de lo que entra a la API. Funciones puras (sin Nest ni base de datos) para poder probarlas solas.
 * Devuelven la lista de errores en español; lista vacía = válido.
 */
import { CLAVES, DATOS_MUESTRAS, esClave, type ClaveDato } from './catalogo.js';

export const MAX_MUESTRAS_POR_ARREGLO = 4000;

const esNum = (x: unknown): x is number => typeof x === 'number' && Number.isFinite(x);
const esFechaIso = (x: unknown): boolean => typeof x === 'string' && !Number.isNaN(Date.parse(x));
const esObjeto = (x: unknown): x is Record<string, unknown> => typeof x === 'object' && x !== null && !Array.isArray(x);

/** Paquete que envía el puente cada segundo. Todo viene en bruto: aquí NO hay promedios ni estimaciones. */
export interface Paquete {
  id_sesion: number;
  dispositivo: string;
  direccion_mac?: string | null;
  timestamp: string;
  frecuencia_cardiaca?: number | null;
  rr_ms?: number[] | null;
  fc_crudo?: string | null;
  [arreglo: string]: unknown;
}

export function validarPaquete(b: unknown): string[] {
  if (!esObjeto(b)) return ['cuerpo vacío o no es JSON'];
  const e: string[] = [];
  if (!Number.isInteger(b.id_sesion)) e.push('id_sesion requerido (entero)');
  if (typeof b.dispositivo !== 'string' || !b.dispositivo.trim()) e.push('dispositivo requerido (string)');
  if (b.direccion_mac != null && typeof b.direccion_mac !== 'string') e.push('direccion_mac debe ser string');
  if (!esFechaIso(b.timestamp)) e.push('timestamp requerido (ISO 8601)');
  const fc = b.frecuencia_cardiaca;
  // 0 = el sensor informa que no tiene lectura (sin contacto / midiendo otra cosa): es un dato crudo válido y se guarda tal cual
  if (fc != null && (!esNum(fc) || (fc !== 0 && (fc < 20 || fc > 250)))) e.push('frecuencia_cardiaca debe ser 0 (sin lectura) o un número entre 20 y 250');
  if (b.rr_ms != null && !(Array.isArray(b.rr_ms) && b.rr_ms.every(esNum))) e.push('rr_ms debe ser un arreglo de números (ms)');
  if (b.fc_crudo != null && !(typeof b.fc_crudo === 'string' && /^[0-9a-fA-F]{0,64}$/.test(b.fc_crudo))) e.push('fc_crudo debe ser hexadecimal');
  for (const def of Object.values(DATOS_MUESTRAS)) {
    const arr = b[def.arreglo];
    if (arr == null) continue;
    if (!Array.isArray(arr)) { e.push(`${def.arreglo} debe ser un arreglo`); continue; }
    if (arr.length > MAX_MUESTRAS_POR_ARREGLO) { e.push(`${def.arreglo}: máximo ${MAX_MUESTRAS_POR_ARREGLO} muestras por envío`); continue; }
    const oblig = def.campos.filter((c) => c.obligatorio).map((c) => c.json);
    const ok = arr.every((m) => esObjeto(m) && esFechaIso(m.timestamp) && oblig.every((c) => esNum(m[c])));
    if (!ok) e.push(`cada muestra de ${def.arreglo} necesita timestamp (ISO) y ${oblig.join(', ')} numéricos`);
  }
  return e;
}

export interface InicioSesion { id_sujeto: number; datos: ClaveDato[]; nombre_sesion?: string }

export function normalizarMac(valor: unknown): string | null {
  if (typeof valor !== 'string') return null;
  const hex = valor.trim().replace(/[:-]/g, '').toUpperCase();
  return /^[0-9A-F]{12}$/.test(hex) ? hex.match(/../g)!.join(':') : null;
}

export interface AsignacionSensor {
  direccion_mac: string;
  id_sujeto: number;
  ubicacion: string | null;
  datos: ClaveDato[];
}

function validarDatos(entrada: unknown, errores: string[], prefijo = ''): ClaveDato[] {
  const datos = Array.isArray(entrada) ? entrada : [];
  if (!datos.length) errores.push(prefijo + 'elige al menos un dato para medir (datos)');
  if (!datos.every(esClave)) errores.push(prefijo + 'datos válidos: ' + CLAVES.join(', '));
  return CLAVES.filter((c) => datos.includes(c));
}

export function validarNombreSesion(nombre: unknown, errores: string[]): string | undefined {
  if (nombre == null) return;
  if (typeof nombre !== 'string' || nombre.length > 120) {
    errores.push('nombre_sesion debe ser texto de hasta 120 caracteres');
    return;
  }
  return nombre.trim() || undefined;
}

export function validarAsignaciones(asignaciones: unknown, datosComunes: unknown): { errores: string[]; valor: AsignacionSensor[] } {
  if (!Array.isArray(asignaciones) || asignaciones.length === 0) {
    return { errores: ['selecciona al menos un sensor para grabar'], valor: [] };
  }
  const errores: string[] = [];
  const valor: AsignacionSensor[] = [];
  const datosPorDefecto = datosComunes === undefined ? undefined : validarDatos(datosComunes, errores);
  const vistas = new Set<string>();
  for (const [i, asignacion] of asignaciones.entries()) {
    const mac = normalizarMac(asignacion?.direccion_mac);
    const id = asignacion?.id_sujeto;
    const ubicacion = asignacion?.ubicacion;
    if (!mac || !Number.isSafeInteger(id) || id <= 0 ||
        (ubicacion != null && (typeof ubicacion !== 'string' || ubicacion.length > 80))) {
      errores.push(`asignación ${i + 1}: indica una MAC válida, un sujeto y una ubicación de hasta 80 caracteres`);
    } else if (vistas.has(mac)) {
      errores.push(`el sensor ${mac} está asignado más de una vez`);
    } else {
      vistas.add(mac);
      const datos = asignacion.datos === undefined && datosPorDefecto !== undefined
        ? datosPorDefecto
        : validarDatos(asignacion.datos, errores, `sensor ${mac}: `);
      valor.push({ direccion_mac: mac, id_sujeto: id, ubicacion: ubicacion?.trim() || null, datos });
    }
  }
  return { errores, valor };
}

export function validarInicio(b: unknown): { errores: string[]; valor?: InicioSesion } {
  if (!esObjeto(b)) return { errores: ['cuerpo vacío o no es JSON'] };
  const errores: string[] = [];
  if (!Number.isInteger(b.id_sujeto)) errores.push('id_sujeto requerido (entero)');
  const datos = validarDatos(b.datos, errores);
  const nombre_sesion = validarNombreSesion(b.nombre_sesion, errores);
  if (errores.length) return { errores };
  return {
    errores,
    valor: { id_sujeto: b.id_sujeto as number, datos, nombre_sesion },
  };
}
