// Cliente de la API del backend (Nest). Todas las rutas cuelgan de /api.
import { cerrarSesion, sesion } from './auth.js'

async function solicitar(url, opciones = {}) {
  const token = sesion.token
  const headers = new Headers(opciones.headers)
  if (token) headers.set('Authorization', `Bearer ${token}`)

  let respuesta
  try {
    respuesta = await fetch(url, { ...opciones, headers })
  } catch (error) {
    if (opciones.signal?.aborted) throw error
    throw new Error('No se pudo conectar con la API.')
  }
  if (respuesta.status === 401 && token && token === sesion.token) cerrarSesion()
  return respuesta
}

async function pedir(url, opciones = {}) {
  const r = await solicitar(url, opciones)
  const datos = await r.json().catch(() => null)
  if (!r.ok) {
    if ([502, 503, 504].includes(r.status)) throw new Error(`La API no está disponible (HTTP ${r.status}).`)
    throw new Error(datos?.errores?.join('\n') ?? datos?.message ?? `La solicitud falló (HTTP ${r.status}).`)
  }
  if (datos == null) throw new Error('La API no devolvió una respuesta JSON.')
  return datos
}
const post = (url, cuerpo) =>
  pedir(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(cuerpo) })

// Los enlaces <a href> no pueden llevar el token, así que las descargas se piden con fetch y se guardan como archivo.
async function descargar(url, nombre) {
  const r = await solicitar(url)
  if (!r.ok) throw new Error(`No se pudo descargar (${r.status})`)
  const enlace = document.createElement('a')
  enlace.href = URL.createObjectURL(await r.blob())
  enlace.download = nombre
  enlace.click()
  URL.revokeObjectURL(enlace.href)
}

export const api = {
  estado: () => pedir('/api/medicion'),
  iniciar: (asignaciones, nombre_sesion) => post('/api/medicion', { asignaciones, nombre_sesion }),
  detener: () => post('/api/medicion', { midiendo: false }),
  sujetos: () => pedir('/api/sujetos'),
  sensores: () => pedir('/api/sensores'),
  sesiones: (signal) => pedir('/api/sesiones', { signal }),
  ultimo: (id) => pedir(`/api/ultimo?id_sesion=${id}`),
  lecturasActivas: () => pedir('/api/lecturas-activas'),
  series: (id, desde, hasta, max = 1500, signal) =>
    pedir(`/api/sesiones/${id}/series?desde=${new Date(desde).toISOString()}&hasta=${new Date(hasta).toISOString()}&max=${max}`, { signal }),
  descargarJson: (id) => descargar(`/api/sesiones/${id}?descargar=1`, `sesion-${id}.json`),
  descargarCsv: (id, dato) => descargar(`/api/sesiones/${id}/csv/${dato}`, `sesion-${id}-${dato}.csv`),
}
