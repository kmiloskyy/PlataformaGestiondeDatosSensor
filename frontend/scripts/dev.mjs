import concurrently from 'concurrently'
import { consultarApi, urlApi } from './api-dev.mjs'

const argumentosVite = process.argv.slice(2)
const urlFrontend = 'http://localhost:5173'
const destinoLocal = urlApi.protocol === 'http:' && urlApi.pathname === '/' &&
  ['localhost', '127.0.0.1', '[::1]'].includes(urlApi.hostname)

async function frontendEnMarcha() {
  try {
    const respuesta = await fetch(urlFrontend, { signal: AbortSignal.timeout(1000), redirect: 'manual' })
    const html = respuesta.ok ? await respuesta.text() : ''
    return html.includes('<title>PolarSense · Plataforma de monitoreo</title>') && /src="\/src\/main\.js(?:\?[^"]*)?"/.test(html)
  } catch {
    return false
  }
}

async function iniciar() {
  const estado = await consultarApi()
  const iniciarApi = estado === 'libre' && destinoLocal
  if (estado !== 'lista' && !iniciarApi) {
    console.error(estado === 'otra respuesta'
      ? `${urlApi.origin} respondió sin la ruta de salud de PolarSense. Revisa qué servicio ocupa el puerto y su versión.`
      : `No hay una API de PolarSense disponible en ${urlApi.origin}. Revisa la dirección configurada.`)
    process.exitCode = 1
    return
  }

  const comandos = []
  const viteEnMarcha = !process.env.VITE_API_URL && !process.env.PORT && argumentosVite.length === 0 && await frontendEnMarcha()
  if (!viteEnMarcha) {
    comandos.push({
      name: 'frontend',
      command: iniciarApi ? 'node scripts/esperar-api.mjs && npm run dev:frontend -- {@}' : 'npm run dev:frontend -- {@}',
    })
  }
  if (iniciarApi) {
    comandos.push({
      name: 'backend',
      command: 'npm --prefix ../backend run start:dev',
      env: { PORT: urlApi.port || '80' },
    })
  } else {
    console.log(`Usando la API de PolarSense que ya está en ${urlApi.origin}.`)
  }
  if (viteEnMarcha) console.log(`El frontend de PolarSense ya está en ${urlFrontend}.`)
  if (!comandos.length) return

  const { result } = concurrently(comandos, {
    killOthersOn: ['success', 'failure'],
    additionalArguments: argumentosVite,
  })
  try { await result } catch { process.exitCode = 1 }
}

await iniciar()
