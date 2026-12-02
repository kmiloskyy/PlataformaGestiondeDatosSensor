import { setTimeout } from 'node:timers/promises'
import { consultarApi, urlApi } from './api-dev.mjs'

const limite = performance.now() + 60_000

console.log('Esperando a que NestJS termine de arrancar…')

let disponible = false
while (performance.now() < limite) {
  if (await consultarApi() === 'lista') {
    disponible = true
    break
  }
  await setTimeout(750)
}

if (disponible) {
  console.log('API lista. Iniciando Vite…')
} else {
  console.error(`La API no respondió en ${urlApi.origin} en 60 segundos. Revisa los mensajes de [backend] y la conexión a PostgreSQL.`)
  process.exitCode = 1
}
