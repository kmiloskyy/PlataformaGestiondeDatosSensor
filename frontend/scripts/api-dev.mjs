export const destinoApi = process.env.VITE_API_URL ?? `http://localhost:${process.env.PORT || 3000}`
export const urlApi = new URL(destinoApi)
const urlSalud = new URL(`${urlApi.pathname.replace(/\/$/, '')}/api/salud`, urlApi)

export async function consultarApi() {
  let respuesta
  try {
    respuesta = await fetch(urlSalud, { signal: AbortSignal.timeout(1500), redirect: 'manual' })
  } catch (error) {
    const causa = error.cause
    return causa?.code === 'ECONNREFUSED' && (causa.errors ?? []).every((falla) => falla.code === 'ECONNREFUSED')
      ? 'libre'
      : 'sin respuesta'
  }

  if (!respuesta.ok) {
    await respuesta.body?.cancel()
    return 'otra respuesta'
  }
  const salud = await respuesta.json().catch(() => null)
  return salud?.servicio === 'PolarSense' && salud.estado === 'ok' ? 'lista' : 'otra respuesta'
}
