# Aplicación web (src/frontend)

Aplicación Angular de la plataforma: el cascarón (marco vacío por ahora) y la biblioteca `ui` con el
Design System. Se construyó en IT-002 (SPEC-CORE-001, paso 7: solo el marco visual). Las reglas
visuales son las de `docs/04-architecture/diseno-interfaz.md`; la guía de implementación está en
`Prototipo/GUIA-ANGULAR.md`.

## Requisitos

- **Node 26.13.1 LTS** (`.nvmrc`) y npm 11. Con otra versión de Node, `npm ci` se detiene (`engine-strict`).
- Acceso al registro de npm solo para instalar. La aplicación ya compilada no carga nada de internet.

## Comandos (desde `refaccionarias-platform/src/frontend`)

| Qué                                                                                                 | Comando                                                                  |
| --------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------ |
| Instalar (limpio, igual que la integración continua)                                                | `npm ci`                                                                 |
| Servidor de desarrollo                                                                              | `npm start` y abrir <http://localhost:4200>                              |
| Ver la muestra del Design System                                                                    | `npm start` y abrir <http://localhost:4200/muestra> (solo en desarrollo) |
| Lint, con la frontera de `ui`                                                                       | `npm run lint`                                                           |
| Pruebas de componentes (una sola corrida)                                                           | `npm test`                                                               |
| Pruebas de herramientas: contraste, valores sueltos, palabras del giro, frontera, licencias, salida | `npm run test:herramientas`                                              |
| Licencias de los paquetes npm                                                                       | `npm run licencias`                                                      |
| Formato                                                                                             | `npm run formato` (revisa) · `npx prettier --write .` (corrige)          |
| Compilación de producción                                                                           | `npm run build` (sale en `dist/aplicacion/browser`)                      |
| Revisar la salida de producción                                                                     | `npm run salida` (después de compilar)                                   |
| Todo lo anterior, en orden                                                                          | `npm run verificar`                                                      |

## Estructura

```text
src/frontend/
  aplicacion/                 la aplicación (un solo espacio de trabajo, una aplicación: P2)
    src/app/cascaron/         marco: barra superior 52 px, riel 76 px, barra de estado 30 px
    src/app/muestra/          página de muestra, solo en desarrollo
    src/app/muestra.rutas*.ts rutas de la muestra: vacías en producción, reales en desarrollo
  bibliotecas/
    ui/                       Design System: tokens, boton, campo, insignia, aviso, tecla
      tokens/tokens.css       FUENTE de todos los valores visuales (colores, tamaños, sombras)
      tokens/fuentes.css      Inter y JetBrains Mono desde los paquetes @fontsource-variable (OFL-1.1)
      pruebas/                auxiliares de prueba (axe); no entran en la aplicación
    nucleo/                   servicios comunes: por ahora el tema claro/oscuro
  herramientas/               pruebas y guiones que no son Angular (Node)
```

Alias de importación: `@ui` y `@ui/*`, `@nucleo` y `@nucleo/*` (carpetas, no paquetes publicados).
Cada módulo de negocio será otra carpeta de `bibliotecas/` con carga diferida.

## Reglas que vigila el código

- **Frontera de `ui`** (`eslint.config.mjs`): `ui` no importa de `nucleo`, de la aplicación ni de
  bibliotecas de módulo, ni usa rutas relativas que salgan de `ui`. Lo comprueba `npm run lint` y
  `herramientas/frontera-ui.prueba.mjs`. `ui` tampoco menciona palabras del giro
  (`herramientas/palabras-giro.prueba.mjs`; misma lista que la prueba de arquitectura del servidor).
- **Sin valores sueltos:** ningún color, tamaño ni sombra escrito a mano fuera de `tokens.css`
  (`herramientas/valores-sueltos.prueba.mjs`). Si falta un token, se agrega primero a
  `diseno-interfaz.md` y a `tokens.css` por solicitud de cambio.
- **Contraste:** los pares de texto de `tokens.css` superan 4.5:1 en claro y oscuro
  (`herramientas/contraste.prueba.mjs`). Si se cambia un color, esa prueba lo revisa.
- **Accesibilidad:** cada componente se prueba con `axe-core` en cada estado. `axe-core` solo es
  dependencia de desarrollo. En jsdom no calcula contraste: eso lo cubre la prueba anterior.
- **Licencias:** `npm run licencias` falla con paquetes GPL, AGPL, LGPL o sin licencia declarada.
- **Sin internet en ejecución:** las fuentes salen de la propia aplicación. `npm run salida` falla si
  la compilación referencia dominios externos o contiene la página de muestra.
- **Textos de interfaz** en español de México.

## Versiones principales

Angular y CDK 22.3, TypeScript 6.0 (la serie que exige Angular 22), `@lucide/angular` (iconos),
Vitest (ejecutor de pruebas por omisión de Angular) con jsdom, angular-eslint, Prettier y axe-core.
Las versiones exactas están fijadas en `package-lock.json`.

## Fuera de alcance de IT-002

Servir la aplicación desde el servidor de sucursal, trabajador de servicio (PWA), sesión, menú por
permisos, servicio de atajos, llamadas HTTP, pruebas de punta a punta y los demás componentes.
