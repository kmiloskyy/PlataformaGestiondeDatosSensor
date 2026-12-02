import { setTimeout } from 'node:timers/promises'
import { consultarApi, urlApi } from './api-dev.mjs'

const limite = performance.now() + 60_000
console.log('Esperando a que NestJS termine de arrancar…')

let lista = false
while (!lista && performance.now() < limite) {
  lista = await consultarApi() === 'lista'
  if (!lista) await setTimeout(750)
}

if (lista) {
  console.log('API lista. Iniciando Vite…')
} else {
  console.error(`La API no respondió en ${urlApi.origin}. Revisa los mensajes de [backend] y la conexión a PostgreSQL.`)
  process.exitCode = 1
}
