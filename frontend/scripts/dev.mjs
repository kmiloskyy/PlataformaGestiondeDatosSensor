import concurrently from 'concurrently'
import { consultarApi, urlApi } from './api-dev.mjs'

const argumentosVite = process.argv.slice(2)
const urlFrontend = 'http://localhost:5173'
const destinoLocal = urlApi.protocol === 'http:' && ['localhost', '127.0.0.1', '[::1]'].includes(urlApi.hostname)
const estado = await consultarApi()

async function frontendEnMarcha() {
  try {
    const respuesta = await fetch(urlFrontend, { signal: AbortSignal.timeout(1000), redirect: 'manual' })
    const html = respuesta.ok ? await respuesta.text() : ''
    return html.includes('<title>PolarSense · Plataforma de monitoreo</title>') && /src="\/src\/main\.js(?:\?[^"]*)?"/.test(html)
  } catch {
    return false
  }
}

if (estado === 'lista' && argumentosVite.length === 0 && await frontendEnMarcha()) {
  console.log(`PolarSense ya está en marcha en ${urlFrontend}. API en ${urlApi.origin}.`)
} else if (estado === 'lista' || (estado === 'libre' && destinoLocal)) {
  const iniciarApi = estado === 'libre'
  const frontend = {
    name: 'frontend',
    command: iniciarApi ? 'node scripts/esperar-api.mjs && npm run dev:frontend -- {@}' : 'npm run dev:frontend -- {@}',
  }
  const comandos = [frontend]
  if (iniciarApi) {
    comandos.push({
      name: 'backend',
      command: 'npm --prefix ../backend run start:dev',
      env: { PORT: urlApi.port || '80' },
    })
  } else {
    console.log(`Usando la API de PolarSense que ya está en ${urlApi.origin}.`)
  }
  const { result } = concurrently(comandos, { killOthersOn: ['success', 'failure'], additionalArguments: argumentosVite })
  try { await result } catch { process.exitCode = 1 }
} else {
  console.error(estado === 'otra respuesta'
    ? `${urlApi.origin} respondió con otro servicio. Libera ese puerto o configura VITE_API_URL con la dirección de PolarSense.`
    : `No se pudo comprobar la API de PolarSense en ${urlApi.origin}. Revisa esa dirección y vuelve a iniciar.`)
  process.exitCode = 1
}
