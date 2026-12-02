<script setup>
import { computed, ref, shallowRef, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { api } from '../api.js'
import { CONF, NOMBRE, SENSORES, hora } from '../catalogo.js'
import VistaSenal from './VistaSenal.vue'

const props = defineProps({
  sesiones: { type: Array, required: true },
  enVivo: Boolean,
  dispositivos: { type: Object, default: () => ({}) },
})

const segundos = ref(60)
const senal = ref('')
const modo = defineModel('modo', { type: String, required: true })
const resultados = shallowRef({})
const rango = shallowRef(null)
const disponibles = computed(() => SENSORES.filter(({ k }) =>
  Object.hasOwn(CONF, k) && props.sesiones.some((sesion) => sesion.datos.includes(k))))
watch(() => props.enVivo, (enVivo) => {
  if (enVivo && segundos.value === 0) segundos.value = 60
})
watch(disponibles, (opciones) => {
  if (senal.value && !opciones.some(({ k }) => k === senal.value)) senal.value = ''
})

function claves(sesion) {
  return sesion.datos.filter((clave) => Object.hasOwn(CONF, clave) && (!senal.value || senal.value === clave))
}

watch([
  () => props.sesiones.map(({ id_sesion, fecha_fin }) => `${id_sesion}:${fecha_fin ?? ''}`).join(','),
  () => props.enVivo,
  segundos,
], (_, __, limpiar) => {
  const sesiones = props.sesiones
  const enVivo = props.enVivo
  resultados.value = {}
  rango.value = null
  if (!sesiones.length) return
  const inicio = Math.min(...sesiones.map(({ fecha_inicio }) => Date.parse(fecha_inicio)))
  const fin = enVivo ? null : Math.max(...sesiones.map(({ fecha_fin }) => Date.parse(fecha_fin)))

  const control = new AbortController()
  let proxima
  limpiar(() => {
    control.abort()
    clearTimeout(proxima)
  })

  async function cargar() {
    const hasta = Math.max(inicio + 1, fin ?? Date.now())
    const desde = segundos.value ? Math.max(inicio, hasta - segundos.value * 1000) : inicio
    const respuestas = await Promise.allSettled(sesiones.map(({ id_sesion }) =>
      api.series(id_sesion, desde, hasta, 500, control.signal)))
    if (control.signal.aborted) return
    resultados.value = Object.fromEntries(respuestas.map((respuesta, i) => [
      sesiones[i].id_sesion,
      respuesta.status === 'fulfilled' ? { series: respuesta.value.series } : { error: true },
    ]))
    rango.value = { desde, hasta }
    if (enVivo) proxima = setTimeout(cargar, 2000)
  }

  cargar()
}, { immediate: true })
</script>

<template>
  <div class="monitor-graficos">
    <section class="card barra-graficos" aria-label="Controles de gráficos">
      <div>
        <h2>{{ enVivo ? 'Grabación en curso' : 'Última grabación' }}</h2>
        <p class="estado">{{ sesiones.length }} {{ sesiones.length === 1 ? 'sensor' : 'sensores' }}</p>
      </div>
      <div class="controles">
        <label for="intervalo-graficos">Ventana</label>
        <select id="intervalo-graficos" v-model.number="segundos">
          <option :value="15">15 segundos</option>
          <option :value="30">30 segundos</option>
          <option :value="60">1 minuto</option>
          <option :value="300">5 minutos</option>
          <option v-if="!enVivo" :value="0">Completa</option>
        </select>
        <label for="senal-graficos">Señal</label>
        <select id="senal-graficos" v-model="senal">
          <option value="">Todas</option>
          <option v-for="opcion in disponibles" :key="opcion.k" :value="opcion.k">{{ opcion.nombre }}</option>
        </select>
        <label for="modo-graficos">Visualización</label>
        <select id="modo-graficos" v-model="modo">
          <option value="lineas">Líneas</option>
          <option value="numeros">Números</option>
        </select>
      </div>
      <div class="rango-graficos">
        <p v-if="rango" class="estado">{{ hora(rango.desde) }} – {{ hora(rango.hasta) }}</p>
        <RouterLink v-if="enVivo" to="/grabacion">Ir a Grabación en vivo</RouterLink>
        <RouterLink v-else to="/sesiones">Ir a Sesiones y reportes</RouterLink>
      </div>
    </section>

    <div class="cuadricula-graficos">
      <article v-for="sesion in sesiones" :key="sesion.id_sesion" class="card sensor-graficos">
        <header class="cabecera-sensor">
          <h2>{{ sesion.sujeto || 'Sujeto sin nombre' }}</h2>
          <p v-if="sesion.ubicacion" class="ubicacion">{{ sesion.ubicacion }}</p>
          <p class="estado">
            {{ sesion.sensores?.join(', ') || dispositivos[sesion.direccion_mac]?.dispositivo || sesion.direccion_mac || 'Polar' }}
            · Sesión #{{ sesion.id_sesion }}
          </p>
        </header>
        <p v-if="enVivo && dispositivos[sesion.direccion_mac]?.disponible === false" class="estado warn">Sensor sin conexión.</p>
        <p v-if="!resultados[sesion.id_sesion]" class="estado">Cargando señales…</p>
        <p v-else-if="resultados[sesion.id_sesion].error" class="estado err">No se pudieron cargar las señales de este sensor.</p>
        <p v-else-if="!claves(sesion).length" class="estado">La sesión no incluye señales para esta selección.</p>
        <template v-else>
          <div v-for="clave in claves(sesion)" :key="clave" class="senal-grafico">
            <VistaSenal
              v-if="resultados[sesion.id_sesion].series[clave]?.length"
              :clave="clave"
              :puntos="resultados[sesion.id_sesion].series[clave]"
              :desde="rango.desde"
              :hasta="rango.hasta"
              :modo="modo"
            />
            <p v-else class="estado">{{ NOMBRE[clave] }} · Sin lecturas en este tramo.</p>
          </div>
        </template>
        <template v-if="enVivo">
          <p v-for="(mensaje, clave) in dispositivos[sesion.direccion_mac]?.errores" :key="clave" class="estado err">
            {{ NOMBRE[clave] ?? clave }} · {{ mensaje }}
          </p>
        </template>
      </article>
    </div>
  </div>
</template>

<style scoped>
.monitor-graficos { display: grid; gap: 1rem; }
.barra-graficos { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.75rem 1.5rem; }
.barra-graficos h2, .barra-graficos .estado, .barra-graficos .controles { margin: 0; }
.barra-graficos .estado { font-size: 0.875rem; }
.rango-graficos { display: grid; gap: 0.25rem; }
.cuadricula-graficos {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 22rem), 1fr));
  align-items: start;
  gap: 1rem;
}
.cabecera-sensor { padding-bottom: 0.75rem; overflow-wrap: anywhere; }
.cabecera-sensor h2 { margin-bottom: 0.2rem; font-size: 1.25rem; }
.cabecera-sensor .ubicacion { font-weight: 600; color: #334155; }
.cabecera-sensor .estado { margin-bottom: 0; font-size: 0.875rem; }
.senal-grafico { border-top: 1px solid #e2e8f0; }
.senal-grafico :deep(.grafico) { height: 190px; }
</style>
