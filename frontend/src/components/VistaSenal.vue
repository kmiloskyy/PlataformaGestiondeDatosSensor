<script setup>
import { computed } from 'vue'
import { CONF, NOMBRE, hora } from '../catalogo.js'
import GraficoSerie from './GraficoSerie.vue'

const props = defineProps({
  clave: { type: String, required: true },
  puntos: { type: Array, required: true },
  desde: { type: Number, required: true },
  hasta: { type: Number, required: true },
  modo: { type: String, required: true },
})

const definicion = computed(() => CONF[props.clave])
const ultima = computed(() => props.puntos.at(-1))
const formato = new Intl.NumberFormat('es-CL', { maximumFractionDigits: 3 })
</script>

<template>
  <GraficoSerie v-if="modo === 'lineas'" :clave="clave" :puntos="puntos" :desde="desde" :hasta="hasta" />
  <section v-else-if="ultima" class="lectura-numerica">
    <div class="lectura-cabecera">
      <h3>{{ NOMBRE[clave] }}</h3>
      <p>Última lectura del tramo · <time :datetime="new Date(ultima[0]).toISOString()">{{ hora(ultima[0]) }}</time></p>
    </div>
    <dl class="lectura-valores">
      <div v-for="([nombre, color], indice) in definicion.series" :key="nombre" class="lectura-canal" :style="{ borderColor: color }">
        <dt>{{ nombre }}</dt>
        <dd v-if="Number.isFinite(ultima[indice + 1])">
          {{ formato.format(ultima[indice + 1]) }} <small>{{ definicion.unidad }}</small>
        </dd>
        <dd v-else>— <small>Sin lectura</small></dd>
      </div>
    </dl>
  </section>
</template>

<style scoped>
.lectura-numerica { padding: 0.8rem 0; break-inside: avoid; }
.lectura-cabecera { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 0.3rem 1rem; margin-bottom: 0.65rem; }
.lectura-cabecera h3 { margin: 0; }
.lectura-cabecera p { margin: 0; color: #475569; font-size: 0.8rem; }
.lectura-valores { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 8rem), 1fr)); gap: 0.55rem; }
.lectura-canal { min-width: 0; padding: 0.55rem 0.65rem; border-inline-start: 3px solid; border-radius: 6px; background: #f1f5f9; }
.lectura-canal dt { color: #475569; font-size: 0.8rem; font-weight: 600; }
.lectura-canal dd { margin: 0; font-size: clamp(1.15rem, 2.3vw, 1.6rem); font-weight: 700; font-variant-numeric: tabular-nums; overflow-wrap: anywhere; }
.lectura-canal small { color: #475569; font-size: 0.75rem; font-weight: 500; }
</style>
