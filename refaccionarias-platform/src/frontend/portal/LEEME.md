# Aplicación `portal` (IT-635; SPEC-SYN-003 §6, §8 y §11)

Aplicación Angular del portal central, aparte de la de la sucursal (proyecto `portal` de `angular.json`). Solo monta la
biblioteca `bibliotecas/portal` (`@portal`) en `/`.

## Arranque

- `src/portal.config.ts`: router con `rutasDelPortal`, `HttpClient` con **solo** `interceptorDelPortal` y formato es-MX.
  Sin `interceptorSesion`, sin autorización (428), sin identidad de PC y **sin trabajador de servicio**.
- La marca vive en memoria: `provideAppInitializer` llama a `PortalServicio.restaurar()` antes de la primera navegación
  (IT-645), así que recargar con sesión viva no lleva a `entrar`. El tema sale de la preferencia del sistema; el portal no lee
  ni escribe el almacenamiento del navegador.

## Abrirlo en local

1. Arrancar el central (`src/backend/Anfitrion.Central`, con sus llaves del portal fuera del repositorio) escuchando en
   `http://127.0.0.1:5090` (`ASPNETCORE_URLS`), o apuntar `PORTAL_CENTRAL` a donde escuche. No usar el 5000: en macOS lo
   ocupa AirPlay.
2. Desde `src/frontend`: `npm run portal` y abrir <https://localhost:4300>.
3. HTTPS: lo exige la cookie `__Host-`. `ng serve` genera un certificado propio en memoria al arrancar; el navegador
   avisa que no es de confianza y se acepta para esa pestaña. No hay certificados ni llaves en el repositorio y no se toca
   la confianza del sistema. Quien quiera uno propio lo pasa por línea de comandos: `npm run portal -- --ssl-key <llave>
--ssl-cert <certificado>`, con archivos fuera del repositorio.
4. El proxy (`proxy.conf.mjs`) solo reenvía `/api/v1/portal`.

## Compilar y probar

- `npm run build` compila la sucursal y luego el portal (`dist/portal/browser`); `npm run build:portal`, solo el portal.
- `npm run salida` corre además `portal/herramientas/separacion.mjs`: ninguna salida contiene marcas de la otra.
- Pruebas: `ng test portal --no-watch` (arranque) y las de la biblioteca con `ng test aplicacion --no-watch --include
"../../bibliotecas/portal/**/*.spec.ts"`.

## Fuera (fichas siguientes)

Despliegue y que el central sirva los archivos, y pantallas nuevas.
