# frontend

This template should help get you started developing with Vue 3 in Vite.

## Recommended IDE Setup

[VS Code](https://code.visualstudio.com/) + [Vue (Official)](https://marketplace.visualstudio.com/items?itemName=Vue.volar) (and disable Vetur).

## Recommended Browser Setup

- Chromium-based browsers (Chrome, Edge, Brave, etc.):
  - [Vue.js devtools](https://chromewebstore.google.com/detail/vuejs-devtools/nhdogjmejiglipccpnnnanhbledajbpd)
  - [Turn on Custom Object Formatter in Chrome DevTools](http://bit.ly/object-formatters)
- Firefox:
  - [Vue.js devtools](https://addons.mozilla.org/en-US/firefox/addon/vue-js-devtools/)
  - [Turn on Custom Object Formatter in Firefox DevTools](https://fxdx.dev/firefox-devtools-custom-object-formatters/)

## Customize configuration

See [Vite Configuration Reference](https://vite.dev/config/).

## Project Setup

```sh
npm install
```

### Desarrollo local

Instala también las dependencias del backend desde `frontend/`:

```sh
npm --prefix ../backend install
```

Con PostgreSQL en marcha, inicia Vite y NestJS en una sola terminal:

```sh
npm run dev
```

También puedes ejecutar `npm run dev` desde la raíz del proyecto. Si usas un panel de scripts npm del editor, selecciona el `dev` del `package.json` de la raíz.

Si NestJS ya está funcionando, `npm run dev` reutiliza esa API. Si también está abierta la web en `http://localhost:5173`, el comando muestra su dirección. En un arranque nuevo, espera a que responda la API antes de abrir Vite. Ctrl+C detiene los procesos iniciados por el comando.

### Compile and Minify for Production

```sh
npm run build
```
