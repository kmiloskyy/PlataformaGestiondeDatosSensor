<script setup>
import { computed, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import Graficos from '../src/components/Graficos.vue'
import { api } from '../src/api.js'
import { puentes, sesionesActivas, store } from '../src/store.js'

const ultimas = ref(null)
const modo = ref('lineas')
const errorHistorial = ref(false)
const enVivo = computed(() => sesionesActivas.value.length > 0)
const sinConexion = computed(() => Boolean(store.errores.estado))
const sesiones = computed(() => enVivo.value ? sesionesActivas.value : ultimas.value ?? [])
const dispositivos = computed(() => Object.fromEntries(puentes.value.map((sensor) => [sensor.direccion_mac, sensor])))

watch([() => store.estado?.midiendo, sinConexion], async ([midiendo, desconectado], _, limpiar) => {
  if (midiendo !== false || desconectado) return
  const control = new AbortController()
  limpiar(() => control.abort())
  ultimas.value = null
  errorHistorial.value = false
  try {
    const historial = await api.sesiones(control.signal)
    if (control.signal.aborted) return
    const finalizadas = historial.filter((sesion) => sesion.fecha_fin)
    const inicio = finalizadas[0]?.fecha_inicio
    // Las sesiones iniciadas juntas tienen la misma fecha de inicio.
    ultimas.value = inicio ? finalizadas.filter((sesion) => sesion.fecha_inicio === inicio).reverse() : []
  } catch {
    if (!control.signal.aborted) errorHistorial.value = true
  }
}, { immediate: true })
</script>

<template>
  <div class="medicion-view graficos-view">
    <header class="pagina-encabezado">
      <h1>Gráficos</h1>
      <p>Compara las señales de los Polar en la misma ventana de tiempo.</p>
    </header>
    <div v-if="sinConexion" class="card">
      <p class="estado err" role="alert">Sin conexión con la API de grabación.</p>
    </div>
    <div v-else-if="errorHistorial && !enVivo" class="card">
      <p class="estado err" role="alert">No se pudo cargar la última grabación.</p>
      <RouterLink to="/sesiones">Ir a Sesiones y reportes</RouterLink>
    </div>
    <Graficos v-else-if="sesiones.length" v-model:modo="modo" :sesiones="sesiones" :en-vivo="enVivo" :dispositivos="dispositivos" />
    <div v-else class="card">
      <p v-if="!store.estado || ultimas === null" class="estado">Consultando grabaciones…</p>
      <template v-else>
        <p class="estado">Los gráficos aparecerán cuando inicies una grabación.</p>
        <RouterLink to="/grabacion">Ir a Grabación en vivo</RouterLink>
      </template>
    </div>
  </div>
</template>

<style scoped>
.graficos-view { max-width: 1600px; }
</style>
