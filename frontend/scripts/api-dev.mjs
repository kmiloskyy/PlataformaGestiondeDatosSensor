export const destinoApi = process.env.VITE_API_URL ?? `http://localhost:${process.env.PORT || 3000}`
export const urlApi = new URL(destinoApi)
const estadoUrl = new URL(`${urlApi.pathname.replace(/\/$/, '')}/api/medicion`, urlApi)

export async function consultarApi() {
  let respuesta
  try {
    respuesta = await fetch(estadoUrl, { signal: AbortSignal.timeout(1500), redirect: 'manual' })
  } catch (error) {
    const causa = error.cause
    if (causa?.code === 'ECONNREFUSED' && (causa.errors ?? []).every((falla) => falla.code === 'ECONNREFUSED')) {
      return 'libre'
    }
    return 'sin respuesta'
  }

  if (!respuesta.ok) {
    await respuesta.body?.cancel()
    return 'otra respuesta'
  }
  const estado = await respuesta.json().catch(() => null)
  return typeof estado?.midiendo === 'boolean' && Array.isArray(estado.datos) && estado.puente
    ? 'lista'
    : 'otra respuesta'
}
