<script setup>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { api } from '../api.js'
import { SENSORES } from '../catalogo.js'
import { aplicarEstado, asignaciones, disponibles, puentes, sesionesActivas, sondear, store } from '../store.js'

let anteriores, guardadas
try {
  anteriores = JSON.parse(localStorage.getItem('datosElegidos'))
  guardadas = JSON.parse(localStorage.getItem('datosPorSensorPolar'))
} catch { /* almacenamiento no disponible */ }
const porDefecto = Array.isArray(anteriores) ? anteriores : ['fc', 'acc']
const preferencias = reactive(guardadas && typeof guardadas === 'object' && !Array.isArray(guardadas) ? guardadas : {})
const preferidos = (mac) => Array.isArray(preferencias[mac]) ? preferencias[mac] : porDefecto
const nombreSesion = ref('')
const enviando = ref(false)
const error = ref('')
const omitidos = reactive(new Set())
const midiendo = computed(() => Boolean(store.estado?.midiendo))
const sensores = computed(() => puentes.value.map((sensor) => {
  const mac = sensor.direccion_mac
  const asignacion = asignaciones[mac]
  const sujeto = store.sujetos?.find((s) => s.id_sujeto === asignacion?.id_sujeto)
  const disponible = sensor.disponible && !store.errores.estado
  const seleccionable = disponible && sujeto != null && !store.errores.sujetos
  const senales = SENSORES.filter(({ k }) => (sensor.datos_disponibles ?? ['fc']).includes(k))
  return {
    direccion_mac: mac, nombre: sensor.dispositivo, disponible, seleccionable,
    incluido: seleccionable && !omitidos.has(mac),
    id_sujeto: sujeto?.id_sujeto, sujeto: sujeto?.Nombre, ubicacion: asignacion?.ubicacion,
    errorPmd: sensor.errores?.PMD, senales,
    datos: senales.map(({ k }) => k).filter((clave) => preferidos(mac).includes(clave)),
  }
}))
const incluidas = computed(() => sensores.value.filter((s) => s.incluido))
const puedeEnviar = computed(() => store.estado && !store.errores.estado && !enviando.value &&
  (midiendo.value || (incluidas.value.length > 0 && incluidas.value.every((s) => s.datos.length > 0))))

let detenerSondeo
onMounted(() => { detenerSondeo = sondear('sujetos', 10000) })
onBeforeUnmount(() => detenerSondeo?.())

watch(preferencias, (datos) => {
  try { localStorage.setItem('datosPorSensorPolar', JSON.stringify(datos)) } catch { /* almacenamiento no disponible */ }
})

function incluir(mac, usar) {
  if (usar) omitidos.delete(mac)
  else omitidos.add(mac)
}

function elegir(mac, dato, usar) {
  const datos = preferidos(mac)
  preferencias[mac] = usar ? [...new Set([...datos, dato])] : datos.filter((clave) => clave !== dato)
}

async function alternar() {
  if (!puedeEnviar.value) return
  error.value = ''
  enviando.value = true
  try {
    const estado = midiendo.value
      ? await api.detener()
      : await api.iniciar(
        incluidas.value.map(({ direccion_mac, id_sujeto, ubicacion, datos }) => ({ direccion_mac, id_sujeto, ubicacion, datos })),
        nombreSesion.value.trim(),
      )
    aplicarEstado(estado)
  } catch (e) {
    error.value = e.message
  } finally {
    enviando.value = false
  }
}
</script>

<template>
  <form class="card panel-sesion full" @submit.prevent="alternar">
    <h2>Control de grabación</h2>

    <p v-if="midiendo" class="estado ok">{{ sesionesActivas.length }} {{ sesionesActivas.length === 1 ? 'sensor en grabación' : 'sensores en grabación' }}</p>
    <template v-else>
      <fieldset :disabled="enviando">
        <legend>Sensores para esta grabación</legend>
        <div v-if="sensores.length" class="sensores-disponibles">
          <div v-for="sensor in sensores" :key="sensor.direccion_mac" class="sensor-config">
            <label class="sensor-cabecera">
              <input type="checkbox" :disabled="!sensor.seleccionable" :checked="sensor.incluido"
                @change="incluir(sensor.direccion_mac, $event.target.checked)" />
              <span>
                <strong>{{ sensor.nombre || 'Polar' }}</strong>
                <small>{{ sensor.direccion_mac }}</small>
                <small v-if="sensor.sujeto">{{ sensor.sujeto }}<template v-if="sensor.ubicacion"> · {{ sensor.ubicacion }}</template></small>
                <small v-if="!sensor.disponible" class="warn">{{ store.errores.estado ? 'Sin confirmar' : 'Sensor sin conexión' }}</small>
                <small v-else-if="!store.sujetos && !store.errores.sujetos">Cargando sujetos…</small>
                <small v-else-if="sensor.id_sujeto == null && !store.errores.sujetos" class="warn">Asigna un sujeto en Sensores.</small>
              </span>
            </label>
            <fieldset v-if="sensor.incluido" class="senales-sensor">
              <legend>Señales de {{ sensor.nombre || sensor.direccion_mac }}</legend>
              <div class="checks">
                <label v-for="senal in sensor.senales" :key="senal.k">
                  <input type="checkbox" :checked="sensor.datos.includes(senal.k)"
                    @change="elegir(sensor.direccion_mac, senal.k, $event.target.checked)" />
                  <span>{{ senal.nombre }}<small>{{ senal.desc }}</small></span>
                </label>
              </div>
              <p v-if="!sensor.datos.length" class="estado warn">Selecciona al menos una señal para este sensor.</p>
              <p v-if="sensor.errorPmd" class="estado warn">Señales avanzadas pendientes. <RouterLink to="/puente">Ver diagnóstico</RouterLink>.</p>
            </fieldset>
          </div>
        </div>
        <p v-else class="estado">Aún no hay Polar identificados por el puente.</p>
        <RouterLink to="/dispositivos">Asignar sujetos en Sensores</RouterLink>
        <p v-if="store.errores.sujetos" class="estado err" role="alert">No se pudieron consultar los sujetos.</p>
      </fieldset>
      <fieldset :disabled="enviando">
        <label for="nombre-sesion">Nombre de la grabación (opcional)</label>
        <input id="nombre-sesion" v-model="nombreSesion" type="text" maxlength="120" />
      </fieldset>
    </template>

    <button type="submit" :class="midiendo ? 'detener' : 'iniciar'" :disabled="!puedeEnviar">
      {{ enviando ? 'Guardando…' : midiendo ? 'Detener grabación' : 'Iniciar grabación' }}
    </button>
    <p v-if="error" class="estado err" role="alert">{{ error }}</p>
    <p v-if="store.errores.estado" class="estado err" role="alert">{{ store.errores.estado }}</p>
    <p v-else-if="!store.estado" class="estado">Consultando el estado de grabación…</p>
    <p v-else-if="!disponibles.length" class="estado warn">No hay sensores disponibles. <RouterLink to="/puente">Ver diagnóstico</RouterLink>.</p>
  </form>
</template>

<style scoped>
.panel-sesion fieldset { border: 0; min-width: 0; margin-bottom: 1rem; }
.panel-sesion input[type="text"] { width: min(100%, 28rem); }
.sensores-disponibles { display: grid; gap: 0.65rem; margin: 0.5rem 0; }
.sensor-config { border: 1px solid #e2e8f0; border-radius: 8px; padding: 0.75rem; overflow-wrap: anywhere; }
.sensor-cabecera { display: flex; align-items: start; gap: 0.45rem; }
.sensor-cabecera small { display: block; color: #475569; }
.panel-sesion .senales-sensor { margin: 0.7rem 0 0; padding-top: 0.25rem; }
.sensores-disponibles .warn { color: #92400e; }
</style>
