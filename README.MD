# Perseo · Plataforma de gestión de datos de sensores

Perseo permite grabar señales de sensores **Polar Verity Sense** y **Polar H10** conectados por Bluetooth Low Energy (BLE). Desde la web puedes asignar sensores a sujetos de estudio, iniciar una grabación con varios dispositivos, ver las señales en vivo y descargar las muestras para analizarlas.

## Funcionalidades

- Asignar cada sensor a un sujeto y, opcionalmente, registrar su ubicación en el cuerpo.
- Elegir las señales por dispositivo e iniciar una sesión por sensor dentro de una misma grabación.
- Visualizar las lecturas en vivo y consultar las sesiones guardadas en PostgreSQL.
- Exportar una sesión completa en **JSON** o descargar una señal en **CSV**.
- Acceder como **profesor** para gestionar sensores, usuarios y grabaciones, o como **alumno** para consultar y exportar las sesiones propias.

| Sensor | Señales disponibles |
| --- | --- |
| Polar Verity Sense | Frecuencia cardíaca, acelerómetro, giroscopio, magnetómetro, PPG (señal óptica) y PPI (intervalos entre pulsos). |
| Polar H10 | Frecuencia cardíaca, intervalos RR y acelerómetro cuando el dispositivo lo expone por Bluetooth. |

## Arquitectura

El puente de Windows recibe las muestras por BLE y las envía por HTTP a la API. El backend valida y guarda las muestras individuales en PostgreSQL. La web usa la API para gestionar grabaciones, consultar lecturas y exportar datos.

| Carpeta | Componente |
| --- | --- |
| [`frontend/`](frontend/) | Interfaz web con Vue 3, Vite y Chart.js. |
| [`backend/`](backend/) | API REST con NestJS, TypeORM y PostgreSQL. |
| [`puente/`](puente/) | Aplicación de consola en C# y .NET para conectar los sensores desde Windows. |
| [`docs/`](docs/) | Documentación del protocolo, el modelo de datos y la captura. |

## Arranque local

### Requisitos

- Node.js **22.18 o posterior dentro de la rama 22**, o **24.12 o posterior**, con npm.
- Docker con Docker Compose para levantar el PostgreSQL 16 incluido en el proyecto, o una instancia de PostgreSQL disponible.
- Para grabar con sensores físicos, un equipo con Windows, Bluetooth LE, el SDK de .NET 10 y al menos un sensor Polar compatible.

### 1. Instalar las dependencias e iniciar PostgreSQL

Ejecutá estos comandos desde la raíz del repositorio.

```powershell
npm --prefix backend ci
npm --prefix frontend ci
docker compose -f backend/docker-compose.yml up -d
```

Con Docker Compose, el backend usa los valores locales definidos en el proyecto. Si usás otra instancia de PostgreSQL, copia[`backend/.env.example`](backend/.env.example) a `backend/.env` y completá `DB_HOST`, `DB_PORT`, `DB_USERNAME`, `DB_PASSWORD` y `DB_DATABASE`. `AUTH_SECRET` permite conservar la validez de las sesiones de usuario al reiniciar la API.

### 2. Iniciar la API y la web

```powershell
npm run dev
```

Abrí la [interfaz web](http://localhost:5173). El comando inicia NestJS y luego Vite. Podés comprobar el arranque de la API en la [ruta de salud](http://localhost:3000/api/salud).

En desarrollo, con la carga de datos de demostración habilitada, puedes ingresar con estas cuentas locales.

| Rol | Correo | Contraseña |
| --- | --- | --- |
| Profesor | `demo@polar.cl` | `polar1234` |
| Alumno | `alumno@polar.cl` | `polar1234` |

### 3. Conectar el puente y grabar

Empareja los dispositivos Polar en la configuración Bluetooth de Windows. Con la API en marcha, abre otra terminal en la raíz del repositorio y ejecutá el puente.

```powershell
Set-Location puente
dotnet build -c Release -o bin
.\bin\puente-polar.exe
```

1. Entra como profesor y abre **Sensores** para asignar cada dispositivo detectado a un sujeto de estudio.
2. En **Grabación en vivo**, selecciona los sensores y las señales que queres registrar. Inicia la grabación y consulta las lecturas en **Gráficos**.
3. Detené la grabación y abre **Sesiones y reportes** para revisar las muestras o descargarlas.

## Comandos de desarrollo

| Comando desde la raíz | Tarea |
| --- | --- |
| `npm --prefix backend test` | Ejecutar las pruebas unitarias del backend. |
| `npm --prefix backend run build` | Compilar la API NestJS. |
| `npm --prefix frontend run build` | Generar la compilación de producción de la web. |

## Documentación técnica

- [Documentación del sistema](docs/DOCUMENTACION_SISTEMA.md)
- [Integración de la web con el puente](frontend/README_INTEGRACION.md)
- [Configuración y uso del puente Bluetooth](puente/README.md)
