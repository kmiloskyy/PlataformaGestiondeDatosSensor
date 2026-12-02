// Cliente de la API del backend (Nest). Todas las rutas cuelgan de /api.
async function pedir(url, opciones) {
  const r = await fetch(url, opciones)
  const datos = await r.json().catch(() => null)
  if (!r.ok) throw new Error(datos?.errores?.join('\n') ?? datos?.message ?? `Error ${r.status}`)
  if (datos == null) throw new Error('La API no devolvió una respuesta JSON.')
  return datos
}
const post = (url, cuerpo) =>
  pedir(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(cuerpo) })

export const api = {
  estado: () => pedir('/api/medicion'),
  iniciar: (asignaciones, datos, nombre_sesion) => post('/api/medicion', { asignaciones, datos, nombre_sesion }),
  detener: () => post('/api/medicion', { midiendo: false }),
  sujetos: () => pedir('/api/sujetos'),
  sensores: () => pedir('/api/sensores'),
  sesiones: (signal) => pedir('/api/sesiones', { signal }),
  ultimo: (id) => pedir(`/api/ultimo?id_sesion=${id}`),
  lecturasActivas: () => pedir('/api/lecturas-activas'),
  series: (id, desde, hasta, max = 1500, signal) =>
    pedir(`/api/sesiones/${id}/series?desde=${new Date(desde).toISOString()}&hasta=${new Date(hasta).toISOString()}&max=${max}`, { signal }),
  urlJson: (id) => `/api/sesiones/${id}?descargar=1`,
  urlCsv: (id, dato) => `/api/sesiones/${id}/csv/${dato}`,
}
