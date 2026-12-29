# Aplicación web (src/frontend)

Aplicación Angular de la plataforma: el cascarón (inicio de sesión, riel, paleta de comandos y bloqueo de pantalla,
IT-012) y la biblioteca `ui` con el Design System. Se construyó en IT-002 (SPEC-CORE-001, paso 7: solo el marco visual) y se amplió en
IT-006 con búsqueda, tabla de datos, panel lateral y diálogo. Las reglas
visuales son las de `docs/04-architecture/diseno-interfaz.md`; la guía de implementación está en
`Prototipo/GUIA-ANGULAR.md`.

## Requisitos

- **Node 26.13.1 LTS** (`.nvmrc`) y npm 11. Con otra versión de Node, `npm ci` se detiene (`engine-strict`).
- Acceso al registro de npm solo para instalar. La aplicación ya compilada no carga nada de internet.
- Scripts de instalación: `allowScripts` de `package.json` (npm 11) los declara todos y ninguno se
  ejecuta. `esbuild`, `lmdb`, `msgpackr-extract` y `@parcel/watcher` están negados: sus scripts solo
  verifican o recompilan binarios opcionales (caché y modo `watch`) y sin ellos la compilación y las
  pruebas funcionan igual (se comprobó). Un paquete nuevo con scripts hace que `npm ci` avise: se
  revisa y se aprueba con `npm install-scripts approve <paquete>` o se niega con `deny`.

## Comandos (desde `refaccionarias-platform/src/frontend`)

| Qué                                                                                                 | Comando                                                                     |
| --------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| Instalar (limpio, igual que la integración continua)                                                | `npm ci`                                                                    |
| Servidor de desarrollo                                                                              | `npm start` y abrir <http://localhost:4200>                                 |
| Portal central en desarrollo (HTTPS, IT-635; ver `portal/LEEME.md`)                                 | `npm run portal` y abrir <https://localhost:4300>                           |
| Ver la muestra del Design System                                                                    | `npm start` y abrir <http://localhost:4200/muestra> (solo en desarrollo)    |
| Lint, con la frontera de `ui`                                                                       | `npm run lint`                                                              |
| Pruebas de componentes (una sola corrida)                                                           | `npm test`                                                                  |
| Pruebas de herramientas: contraste, valores sueltos, palabras del giro, frontera, licencias, salida | `npm run test:herramientas`                                                 |
| Licencias de los paquetes npm                                                                       | `npm run licencias`                                                         |
| Formato                                                                                             | `npm run formato` (revisa) · `npx prettier --write .` (corrige)             |
| Compilación de producción (sucursal y portal)                                                       | `npm run build` (sale en `dist/aplicacion/browser` y `dist/portal/browser`) |
| Revisar la salida de producción                                                                     | `npm run salida` (después de compilar)                                      |
| Todo lo anterior, en orden                                                                          | `npm run verificar`                                                         |

## Windows y Linux (IT-019; NFR-COM-02, DEC-085)

La plataforma funciona en ambos sistemas y la integración continua corre el frontend en `ubuntu-latest` y `windows-latest` (la batería completa, `npm run verificar`). Reglas para las herramientas de `herramientas/`:

- Rutas de archivo desde `import.meta.url` con `rutaDe` (`rutas.mjs`, que usa `fileURLToPath`), nunca con `new URL(...).pathname`: en Windows da `/C:/...` y rompe `fs`. Las rutas que se comparan o se muestran llevan `/` (`conBarras`).
- La caducidad de las excepciones de `npm audit` se mide en hora universal (`hoyUtc`), igual en cualquier zona horaria.
- El repositorio guarda LF (`.gitattributes`): sin él, un clon en Windows con CRLF rompe el formato y las pruebas que cuentan líneas.
- En los pasos de la integración continua con `bash` (`shell: bash`) funcionan igual en ambos sistemas; en Windows viene Git Bash.
- Las pruebas de integración del servidor necesitan contenedores Linux (MySQL) y se quedan solo en Ubuntu (ver `backend.yml`); en Windows corren la compilación con `-warnaserror` y las pruebas unitarias y de arquitectura.

## Estructura

```text
src/frontend/
  aplicacion/                 la aplicación de la sucursal
  portal/                     la aplicación del portal central (IT-635): monta bibliotecas/portal
    src/app/cascaron/         marco: barra superior 52 px, riel 76 px, barra de estado 30 px
    src/app/muestra/          página de muestra, solo en desarrollo
    src/app/muestra.rutas*.ts rutas de la muestra: vacías en producción, reales en desarrollo
  bibliotecas/
    ui/                       Design System: tokens, boton, campo, insignia, aviso, tecla (IT-002);
                              busqueda, tabla, superposicion (panel y diálogo), estado-vacio y
                              esqueleto (IT-006)
      tokens/tokens.css       FUENTE de todos los valores visuales (colores, tamaños, sombras)
      tokens/fuentes.css      Inter y JetBrains Mono desde los paquetes @fontsource-variable (OFL-1.1)
      pruebas/                auxiliares de prueba (axe); no entran en la aplicación
    nucleo/                   servicios comunes: por ahora el tema claro/oscuro
  herramientas/               pruebas y guiones que no son Angular (Node)
```

Alias de importación: `@ui` y `@ui/*`, `@nucleo` y `@nucleo/*`, `@portal` (carpetas, no paquetes publicados). El lint
impide que `aplicacion` o `nucleo` importen el portal y que el portal importe la sesión, la autorización, la PC o la
actualización de la sucursal; `npm run salida` comprueba lo mismo en la salida compilada.

**Paquete inicial (presupuesto de 500 kB).** Un barril (`@ui`, `@nucleo`) deja en el paquete inicial todo lo que
re-exporta, aunque solo lo use una pantalla de carga diferida. Por eso: el código del arranque y del inicio de
sesión importa por ruta directa (`@ui/boton/boton`, `@nucleo/sesion/sesion.servicio`); los componentes pesados
(tabla, selector, búsqueda, segmentado, pestañas, contador) se importan de `@ui/pesados` y la administración de CORE
de `@nucleo/administracion`, solo desde código diferido; el cascarón se carga con `@defer` al abrir la sesión; y los
datos de las secciones sin iconos están en `cascaron/secciones.ts`. `herramientas/bundle-inicial.prueba.mjs` vigila
estas reglas. Medido (IT-016): 597.74 kB antes, 417.21 kB después.
Cada módulo de negocio será otra carpeta de `bibliotecas/` con carga diferida.

## Venta de mostrador y caja en la interfaz (IT-033)

Todo detrás de la bandera `venPos` (apagada en `entorno.ts` y `entorno.desarrollo.ts` hasta que el servidor de ventas y
caja esté integrado): apagada, `/venta`, `/ventas` y `/caja` siguen siendo la pantalla pendiente. El contrato es SPEC-VEN-001
§6.1 y SPEC-POS-001 §5.1 (`bibliotecas/nucleo/ventas/` y `bibliotecas/nucleo/pos/`: tipos, mensajes y servicios, solo desde
código diferido; sin palabras del giro, lo vigila `herramientas/giro-ventas.prueba.mjs`). Pantallas en
`aplicacion/src/app/ventas/`:

| Pantalla               | Permiso                                                                                    | Notas                                                                                                                                                                                                             |
| ---------------------- | ------------------------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Venta de mostrador     | `ven.venta.crear` (cobrar: `pos.cobro.registrar`)                                          | `F2` busca, Enter agrega, `F3` cliente, `F8` en espera, `F9` cobra, `Alt+C` vende a crédito (bandera `fin`, solo con cliente; la línea se ve con `fin.credito.administrar`). La búsqueda es un punto de extensión |
| Documentos y en espera | `ven.venta.crear` o `rep.ventas.consultar`                                                 | Un documento confirmado no se edita ni se borra; reimprimir es una copia                                                                                                                                          |
| Reglas de descuento    | `cat.precio.administrar`                                                                   | No se borran: se desactivan                                                                                                                                                                                       |
| Mi turno, pendientes   | `pos.turno.abrir`, `pos.movimiento.registrar`, `pos.corte.realizar`, `pos.cobro.registrar` | Corte a ciegas: el esperado no entra a la memoria con el turno abierto                                                                                                                                            |
| Turnos y cajas         | `pos.turno.reabrir`; `core.sucursal.administrar`                                           | Reabrir exige motivo y no pide 428                                                                                                                                                                                |

Reglas que no se rompen: la pantalla **no decide dinero** (muestra lo que calcula el servidor y manda `totalEsperado`); con la
respuesta perdida de un cobro el envío queda congelado (misma clave, mismo cuerpo) y solo se repite o se consulta; el diario
local (`nucleo/pos/diario-de-cobro.ts`, única excepción de `localStorage`) guarda solo identificadores; formas de pago, motivos,
topes y leyendas vienen del servidor y, sin ellos, la pantalla lo dice. Cada código leído entra a una cola (`cola-de-lectura.ts`): se agrega en orden aunque las respuestas lleguen revueltas, y uno sin resultado, con varios o con error queda visible hasta atenderlo y no deja cobrar. El diario distingue pestañas (dueño y latido): una pestaña no consulta ni borra el cobro en curso de otra viva. El comprobante se diseña para la térmica de 80 mm
(DEC-136; 58 mm es opción) y se imprime por el controlador de Windows desde el navegador: sin comandos directos a la impresora
ni al cajón.

## Recorrido contra el servidor real (IT-049)

Un solo comando, **a mano** (no corre en la integración continua ni en `npm run verificar`: necesita Docker, el SDK de .NET y red
para bajar Playwright):

```text
export PATH=/opt/dotnet:$PATH DOTNET_ROOT=/opt/dotnet        # si dotnet no está en el PATH
node herramientas/recorrido/recorrido.mjs [--capturas <carpeta>] [--reusar-web <carpeta>]
```

Levanta desde cero un MySQL propio (contenedor con nombre propio), el servidor compilado en Release (lo compila si falta) y una
**copia** de la aplicación con `venPos` y `fin` encendidas (`entorno.ts` no se toca); siembra datos inventados por la API
(contraseñas al azar que no se imprimen); opera con un navegador real en un contenedor de Playwright (clics, teclado y atajos; nunca
`page.goto`, que perdería la sesión) y comprueba al centavo contra su propio cálculo, la API y la base. **Apaga todo siempre**, aunque
falle. Recorre: abrir turno (fondo 500.00), venta de contado (2 piezas, paga 300.00, cambio 68.00), corte de red en mitad del cobro
sin duplicar, venta a crédito (3 piezas), la línea del cliente vista por el supervisor, abono de 100.00, retiro de 150.00, arqueo a
ciegas, corte con diferencia de 2.00 que autoriza el supervisor desde su sesión, y el corte del turno de otra persona con motivo.
Comprueba también: nada de diferencia ni esperado en la pantalla del cajero antes del cierre, sin duplicados, sin errores de consola
(se descuentan el 404 de «sin turno», el 428 de la autorización y el corte de red provocado), sin 5xx y sin desplazamiento horizontal a
1280×720. Las capturas (tema claro y oscuro) van a la carpeta de `--capturas` (por omisión, la temporal del sistema), nunca al
repositorio. `--reusar-web <carpeta>` guarda la copia compilada para repetir el guion sin recompilar (solo para depurar).

### Instalación de verdad y vueltas baratas (IT-057)

El servidor del recorrido opera como en una instalación (IT-055): `entorno-real.mjs` crea dos cuentas en el MySQL desechable, `plataforma_mig`
(dueña de la estructura; solo la llevan `primera-configuracion` y `migrar`) y `plataforma_app` (la del servicio, sin nada hasta que
`migrar` concede tabla por tabla), y arranca el servicio con `EjecutarAlArrancar=false`. Un privilegio que falta sale como 500 con
`command denied … for table` en `servidor.log`: es un defecto del servidor, no del guion.

Para iterar sobre un guion (con `RECORRIDO_NOMBRE` y `RECORRIDO_CLAVE_ROOT` definidos, valores cualquiera y ficticios):
`recorrido.mjs reportes --reusar-web <carpeta> --mantener` deja MySQL y servidor vivos y guarda lo sembrado en `<carpeta>/entorno.json`;
las vueltas siguientes usan `--reusar-entorno` (sin MySQL, servidor ni siembra), `--recompilar-web` si cambió la pantalla,
`--fases 2,6` y `--reportes cobros,ventas` (solo el guion de reportes); `--apagar` lo detiene y lo borra. Cada espera del guion de
reportes es de 8 s y, al agotarse, deja captura y causa (pantalla y últimas peticiones) en la carpeta de capturas.

### Recorridos de compras y cotizaciones (IT-052)

`recorrido.mjs` acepta qué recorrer: `node herramientas/recorrido/recorrido.mjs [venta] [compras] [cotizaciones] [menus] [opciones]`. Sin
nombres corre los cinco, en ese orden, sobre **un solo** servidor y una sola siembra. Cada recorrido son dos archivos con el mismo
nombre: `navegador/<nombre>.mjs` (el guion que opera la pantalla, sin `page.goto`) y `<nombre>.mjs` (`preparar` siembra lo propio y
`comprobar` verifica al centavo contra su cálculo, la API y la base). Las banderas `com` y `cotizaciones` se encienden solo en la
copia de la aplicación; `entorno.ts` no se toca.

| Recorrido      | Qué hace                                                                                                                                                                                                                                       | Qué prueba                                                                                                                                                |
| -------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `compras`      | Compra, recepción parcial con dañados y corte de red al recibir, excedente que autoriza otra persona, corrección, devolución al proveedor, historial de costo y existencia. Se corre con y sin costo: un almacenista sin `cat.costo.consultar` | Sin duplicar la recepción tras el corte, costo promedio y existencia al centavo, y ningún costo en pantalla, aviso ni PDF sin el permiso                  |
| `cotizaciones` | Cotiza con 10 % de descuento autorizado por otra persona, baja el PDF y lo convierte a imagen, convierte 1 pieza y la cobra, sube la lista a 130.00 y convierte el resto, pierde una con motivo y encuentra una vencida                        | El precio firme (104.40) con la lista en 130.00, total, base e IVA al centavo, sin ventas duplicadas, PDF con folio, cliente y total, sin costo ni margen |

### Recorrido automotriz (IT-054)

`node herramientas/recorrido/recorrido.mjs automotriz` (o junto con los demás: `venta compras cotizaciones automotriz devoluciones menus`, 886 comprobaciones). La bandera `aut` se enciende solo en la copia de la aplicación; `entorno.ts` no se toca. Carga paquetes (con errores, sano y de 5,120 filas en segundo plano), busca por alterno, equivalente y pieza sustituida, revisa una aplicación, asigna vehículo a una unidad, vende buscando por alterno y comprueba que quien no tiene `cat.precio.consultar` no ve precios. Usa la caja C4 (C3 es de cotizaciones) y repone la lista de BAL-001 a 116.00 porque cotizaciones la deja en 130.00. Un vehículo sin motor no admite aplicaciones de tipos que dependen del motor (la importación lo rechaza), por eso el aviso `aut.motor_requerido` del servidor solo se prueba en los componentes. Pantallas: `aplicacion/src/app/automotriz/` (la carga de versiones va plegada para que la lista quede a la vista a 720 px).

### Recorrido de menús por rol (IT-052)

`node herramientas/recorrido/recorrido.mjs menus` (o junto con los otros). Para cada rol de origen del servidor (Cajero, Vendedor, Supervisor, Gerente de sucursal, Almacenista, Comprador, Administrativo, Dirección (consulta) y Administrador de empresa) el orquestador **copia el rol** (`POST /core/roles/{id}/copiar`), crea una persona con la copia asignada, y el navegador entra, abre cada sección del riel y cada subsección. Comprueba: el menú tiene secciones; ninguna pantalla dice «pendiente» ni queda vacía; sin 403, errores de consola ni 5xx; sin desplazamiento horizontal a 1280×720; el rótulo del riel no se parte a media palabra (solo «Administración» y «Existencias» llevan guion blando). Imprime el menú de cada rol. Capturas claras de todo y oscuras de la primera sección, en `--capturas`.

Los otros recorridos usan copias de roles de origen donde alcanzan (`usuarioConOrigen` en `sembrar.mjs`): cajeros (Cajero), comprador, almacenista y administrador (Comprador, Almacenista, Administrador de empresa) y el gerente que autoriza el descuento. Donde el rol de origen no alcanza lleva su rol armado a mano o la copia del administrador, y está dicho en el código: el Vendedor no abre turno ni cobra (`pos.turno.abrir`, `pos.cobro.registrar`); el Supervisor no ve la línea de crédito ni autoriza excedentes (`fin.credito.administrar`, `fin.credito.autorizar_excedente`); `com.recepcion.autorizar` solo la trae el Administrador de empresa.

La autorización del descuento se hace en el diálogo «Autorizar aquí», que a 1280×720 mide más que la ventana: su cuerpo se desplaza y
los botones quedan pegados al borde de abajo (`dialogo-autorizacion.ts`, con su prueba).

### Recorridos del mostrador: solo teclado y «sin respuesta» (IT-305)

`node herramientas/recorrido/recorrido.mjs teclado sin-respuesta`. Cada uno siembra lo suyo (cajero, caja y datos inventados).

`teclado` (CP-POS-55, FR-POS-009): entra, va a «Venta», captura tres líneas como las lee el escáner, cobra con F9 y Enter y empieza
otra venta, sin un solo evento de ratón.

`sin-respuesta` (DEC-214, B1 y C1 a C4): pierde en el navegador la respuesta de un cobro de abono (A a E) y de una reversa de abono
(F a K): registrada o no, plazo de 30 s, recarga, clave de más de 24 h, otra pestaña, otra persona y un 403 simulado. Las sondas son
los `POST` sin cuerpo a `/pos/cobros` y `/pos/reembolsos`; se cuentan una por una y al final se revisan abonos y estados en el servidor.

## Inventarios en la interfaz (IT-030)

Todo detrás de la bandera `inv` (apagada en `entorno.ts` y `entorno.desarrollo.ts` hasta que el servidor de IT-031 esté
integrado): apagada, `/existencias` sigue siendo la pantalla pendiente. El contrato es SPEC-INV-001 §5.1 y SPEC-INV-002
§5.1 (`bibliotecas/nucleo/inventarios/`: tipos, mensajes y `InventariosServicio`, que solo importan las pantallas
diferidas). Las pantallas viven en `aplicacion/src/app/inventarios/`:

| Subsección                | Permiso                                                               | Notas                                                                                            |
| ------------------------- | --------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------ |
| Existencias y kardex      | `inv.existencia.consultar`                                            | Solo consulta: nada edita una existencia ni un movimiento. «Registrar movimiento» crea uno nuevo |
| Reservas, negativos       | `inv.existencia.consultar`                                            | Liberar pide `inv.reserva.liberar` y motivo                                                      |
| Valuación                 | `cat.costo.consultar`                                                 | Sin el permiso no se pide ni se muestra                                                          |
| Almacenes y ubicaciones   | leer `inv.existencia.consultar`; escribir `core.sucursal.administrar` | Hay tipo «no vendible»                                                                           |
| Existencia inicial        | `inv.movimiento.registrar` y `cat.costo.consultar`                    | Plantilla del servidor; simular y aplicar con su huella                                          |
| Conteos                   | `inv.conteo.ejecutar` o `inv.ajuste.autorizar`                        | A ciegas, captura con lector o teclado; lo no contado es «Sin contar», nunca cero                |
| Ajustes y mermas          | `inv.ajuste.solicitar` o `inv.ajuste.autorizar`                       |                                                                                                  |
| Traspasos                 | `inv.traspaso.solicitar`, `.autorizar` o `.recibir`                   | Recepción incremental con lector                                                                 |
| Mínimos y máximos         | `inv.movimiento.registrar`                                            | Lo no definido se dice «Sin definir»                                                             |
| Resurtido, sin movimiento | `inv.existencia.consultar`                                            | Los días los escribe quien consulta: no hay valor por omisión                                    |

Reglas que las pruebas vigilan: el costo (`costoUnitario`, `costoPromedio`, `valor`) solo se muestra y se envía con
`cat.costo.consultar`; una captura de conteo manda solo lo capturado y reintenta con la misma `Idempotency-Key`; la PC
solo abre la sección si su tipo admite `inv` (`modulosDeLaPc`).

## Componentes de `ui` (IT-006)

Todos se importan de `@ui`. Ninguno tiene lógica de negocio ni llama al servidor: reciben datos y
emiten eventos. Cada uno se ve en `/muestra` (solo en desarrollo).

| Componente              | Cómo se usa                                                                                                 | Eventos y notas                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| ----------------------- | ----------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ui-busqueda`           | `<ui-busqueda etiqueta="…" tamano="principal" atajo="F2" [(valor)]="texto" [retardo]="250" />`              | `buscar` (texto, tras `retardo` ms sin escribir y al limpiar), `accion` (Enter, cancela el retardo). `enfocar()` pasa el foco al campo. `principal` mide 52 px y `lista` 34 px. La normalización de códigos y la tolerancia a errores son del servidor                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              |
| `ui-tabla`              | `<ui-tabla etiqueta="…" [columnas]="…" [filas]="…" [claveFila]="…" accionVacio="…" />`                      | Columnas `texto`, `codigo` (monoespaciada) y `cifra` (derecha, cifras tabulares), con `valor` o `plantilla` propios. `seleccionable` `ninguna`, `simple` o `multiple` con `[(seleccion)]` (claves de fila). `[(orden)]` con `ascendente`, `descendente` o sin orden: la pantalla ordena `filas`. `cargando` muestra esqueleto; sin filas, el estado vacío con su acción (`accionVacioElegida`). `activar` con Enter o doble clic. Lista virtual del CDK de `altoFila` px (50 a 62; 56 por omisión): quien la use le da un alto (por ejemplo, un contenedor con altura) La fila activa se guarda por `claveFila` (`claveActiva`), no por índice: el clic la deja activa aunque la fila no sea seleccionable, con `aria-current="true"` y estilo propio (fondo suave, franja izquierda de 3 px, marco). Regla para tablas propias: la fila activa se guarda por clave del registro, nunca por índice (IT-756: `tabla-reporte` y los resultados de `venta-mostrador`). |
| `SuperposicionServicio` | `abrirPanel(contenido, { titulo, datos })` y `abrirDialogo(...)`                                            | `contenido` es un componente o una `ng-template`. Devuelve una `RefSuperposicion` (`cerrar(resultado)`, `cerrado`). Un componente recibe la referencia y los datos por inyección (`RefSuperposicion`, `DATOS_SUPERPOSICION`); una plantilla, en `let-datos` y `let-ref="ref"`. El panel cierra con el fondo por omisión; el diálogo, no (`cerrarConFondo`). `rol: 'alertdialog'` para confirmar algo irreversible                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| `ui-estado-vacio`       | `<ui-estado-vacio variante="sin-resultados" titulo="…"><button uiBoton accion>…</button></ui-estado-vacio>` | Siempre lleva la siguiente acción (atributo `accion`); en desarrollo lanza un error si falta                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| `ui-esqueleto`          | `<ui-esqueleto tipo="filas" [cantidad]="6" />`                                                              | Región de estado con «Cargando» para lector de pantalla; sin animación con «reducir movimiento»                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |

**Foco, Esc y overlay (panel y diálogo).** Van sobre `@angular/cdk/dialog`, que a su vez usa el
overlay del CDK. El CDK pone el `role`, `aria-modal`, el título enlazado por `aria-labelledby`, la
trampa de foco y devuelve el foco al elemento que abrió. Al abrir, el foco va al primer control del
cuerpo (o a «Cerrar» si no hay). Esc y el fondo los atiende el servicio, para poder desactivar el
fondo sin perder Esc. La pantalla de fondo no se destruye.

**Tabla y teclado.** La tabla es una sola parada con Tab (`role="grid"` con `aria-activedescendant`,
porque las filas de una lista virtual se reciclan): flechas, Inicio, Fin, RePág y AvPág mueven la fila
activa; Enter emite `activar`; Espacio selecciona.

## Componentes de `ui` (IT-010)

Se importan de `@ui`, como los anteriores, y se ven en `/muestra`. Siguen los patrones WAI-ARIA y no
llaman al servidor.

| Componente                                   | Cómo se usa                                                                                                                                           | Teclado y notas                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| -------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ui-selector`                                | `<ui-selector etiqueta="…" [opciones]="…" [(valor)]="v" [buscable]="true" error="…" [deshabilitado]="…" marcador="…" textoSinResultados="…" />`       | Combobox con listbox sobre el overlay del CDK; el foco se queda en el control y la opción activa va en `aria-activedescendant`. Las opciones son `{ valor, etiqueta, deshabilitada? }`. Flecha abajo o arriba abren y mueven (con vuelta y sin las deshabilitadas), Inicio y Fin, Enter elige, Esc cierra sin cambiar, Tab cierra. Simple: Espacio abre o elige y escribir salta por prefijo (la misma letra repetida recorre las que empiezan igual). `buscable`: escribir filtra sin importar mayúsculas ni acentos; Espacio, Inicio y Fin con la lista cerrada editan el texto |
| `ui-segmentado`                              | `<ui-segmentado etiqueta="…" [opciones]="…" [(valor)]="v" />`                                                                                         | `radiogroup` de 2 a 4 opciones `{ valor, etiqueta, deshabilitada? }` (en desarrollo lanza un error fuera de ese rango). Una sola parada de Tab. Las flechas mueven y eligen, con vuelta; Inicio y Fin; Espacio elige                                                                                                                                                                                                                                                                                                                                                              |
| `ui-pestanas`                                | `<ui-pestanas etiqueta="…" [pestanas]="…" [(activa)]="clave" activacion="automatica" >contenido de la sección activa</ui-pestanas>`                   | `tablist`, `tab` y un `tabpanel` (con `tabindex="0"`) donde se proyecta el contenido; quien lo usa decide qué mostrar según `activa`. Pestañas `{ clave, etiqueta, deshabilitada? }`. Una sola parada de Tab en la lista. Flechas izquierda y derecha, Inicio y Fin; con `activacion="manual"` solo mueven el foco y Enter o Espacio eligen. Solo para las secciones de una ficha                                                                                                                                                                                                 |
| `ui-contador`                                | `<ui-contador etiqueta="Cantidad" [(valor)]="n" [minimo]="0" [maximo]="null" [paso]="1" tamano="tactil" />`                                           | Botones − y + (con `aria-label`) y un `input type="number"`. `tactil` (44 px) o `compacto` (28 px). Los botones se deshabilitan en el límite. El valor escrito se valida al confirmar (Enter o salir del campo): fuera de rango se corrige al límite y un texto que no es número se rechaza, con un mensaje en una región de estado                                                                                                                                                                                                                                               |
| `NotificacionServicio` y `ui-notificaciones` | `inject(NotificacionServicio).mostrar('Cliente guardado', { duracion: 3000, reemplazar: false })`; la aplicación pone `<ui-notificaciones />` una vez | Región `aria-live="polite"` siempre presente; no toma el foco. 3 segundos por omisión. En cola (una a la vez, con «+n» de las que esperan) o con `reemplazar: true` para sustituir a las demás. `cerrar(id?)` y `limpiar()`; el botón «Cerrar notificación» la cierra. Sin animación con «reducir movimiento». Solo para confirmaciones no críticas                                                                                                                                                                                                                               |

## Cascarón y núcleo (IT-012)

La raíz muestra el **inicio de sesión** si no hay sesión y el **cascarón** si la hay (activa,
bloqueada o por reautenticar: es el mismo, para que ni el bloqueo ni el vencimiento destruyan lo capturado). El detalle del servidor está
en `catalogo-api.md` (`/core/sesiones`, `/core/salud`).

| Pieza (`@nucleo`)                         | Qué hace                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| ----------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `SesionServicio`                          | Inicia, renueva, bloquea, desbloquea y cierra. **Tokens solo en memoria** (campos privados; sin `localStorage`, `sessionStorage` ni cookies: recargar la página pide iniciar sesión). Renueva antes de vencer (lo menor entre 60 s y la quinta parte de la vida del acceso) y una sola renovación a la vez. Desbloquear abre una sesión nueva con la contraseña y cierra la anterior. Pide los permisos (`GET /core/sesiones/permisos`) al iniciar, desbloquear y reautenticar, solo en memoria; una respuesta de inicio que llega después de un cierre se ignora (IT-014) |
| `interceptorSesion`                       | Solo para `urlApi`: `X-Correlacion`, `X-Dispositivo` (si el entorno trae token de terminal) y `Authorization`. Un 401 renueva una vez y reintenta una vez; si falla, la sesión pasa a reautenticación (IT-013: pide la contraseña sin perder lo capturado; sin reintentos en bucle; la renovación sigue los vencimientos que devuelve el servidor, sin suponer una duración (DEC-085)). 403 de terminal (`dispositivo_no_autorizado`) lleva a `terminal-no-autorizada` sin descartar nada (IT-014, DEC-090); otro 403 avisa «No tienes permiso»                            |
| `AtajosServicio`                          | Una escucha en el documento. Alcances global, pantalla y diálogo (con un panel o diálogo abierto solo corren los de diálogo). F1, F5, F6, F7, F10, F11 y F12 no se pueden registrar ni se cancelan. Una tecla mantenida no repite. Los atajos con `descripcion` aparecen en la barra de estado                                                                                                                                                                                                                                                                             |
| `ComandosServicio`                        | Registro de la paleta (Ctrl K): cada pantalla suma comandos y los quita al salir                                                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| `ConexionServicio`                        | Consulta `/core/salud` cada 15 s (5 s si falla). «Sin servidor de sucursal» (sin respuesta o base caída: no se cobra) frente a «Sin internet» (el servidor responde, el navegador no tiene salida: se sigue vendiendo). `sincronizando` y `error-sincronizacion` los informará SYN con `reportarSincronizacion`                                                                                                                                                                                                                                                            |
| `provideFormatoMexico`, `formatearMoneda` | `LOCALE_ID` es-MX y formato de pesos, números y fechas con `Intl`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |

**Entorno.** `aplicacion/src/app/entorno.ts` (producción: sin token de terminal; no hay bloqueo por
inactividad, DEC-092: solo el candado manual). La configuración «development» lo
sustituye por `entorno.desarrollo.ts`, con el token FICTICIO del ejemplo del servidor
(`src/backend/desarrollo/.env.ejemplo`); si su `.env` usa otro, cámbielo en ese archivo sin
subirlo. `npm run salida` falla si el token o el nombre de ese archivo aparecen en el paquete de
producción. Hasta que SYN enrole terminales, un servidor de producción rechaza el inicio de sesión
de esta aplicación (403).

**Servidor de desarrollo.** `npm start` sirve en <http://localhost:4200> y reenvía `/api` a
`http://127.0.0.1:5080` (`aplicacion/proxy.conf.json`), que es donde escucha el servidor de
sucursal según `src/backend/LEEME.md`. Con otro puerto: `ng serve --proxy-config otro.json`.
Abra la aplicación con `localhost` y no con `127.0.0.1`: `ng serve` escucha en `localhost`, así que
`http://127.0.0.1:4200` no responde.

**Reautenticación y cierre (IT-013; DEC-088 a).** Cuando la sesión vence (la renovación se rechaza
con 401, o llega la hora en que vence la renovación) `SesionServicio` pasa a `reautenticacion`: descarta
los tokens, conserva al usuario y no toca la pantalla. `PantallaBloqueo` es la misma del bloqueo, con
otro texto («Tu sesión terminó»): pide la contraseña del mismo usuario, abre una sesión nueva y
devuelve el foco al control que lo tenía; con una contraseña mala sigue ahí con el mensaje uniforme.
Todo lo demás queda `inert`, sin destruirse. Quien no es el dueño de la sesión usa «Cerrar sesión»:
`solicitarCierre()` pregunta («¿Cerrar la sesión?») solo si hay captura y descarta al confirmar. Las
pantallas dicen que tienen captura con `CapturaServicio.registrar(() => hayAlgoSinGuardar)` y devuelven
la baja al destruirse; hoy ninguna se registra porque todavía no hay pantallas de captura, de modo que
el cierre aún no pregunta en la aplicación real.

**Terminal revocada (IT-014; DEC-090).** Un 403 `dispositivo_no_autorizado` en cualquier petición, en
la renovación o al reautenticar o desbloquear lleva a `terminal-no-autorizada`: se descartan los tokens,
no la pantalla ni lo capturado (todo queda `inert`). `TerminalNoAutorizada` explica que la PC no está
autorizada y que hay que avisar al administrador; no pide contraseña. Solo se sale con «Cerrar sesión»,
que pregunta si hay captura. Al iniciar sesión desde cero el 403 sigue siendo un aviso en esa pantalla.

**Cambio de contraseña obligatorio (IT-014).** Con `debeCambiarContrasena` aparece `CambioContrasena`
(contraseña actual, nueva y repetida) y el resto del cascarón queda `inert`. Llama a
`POST /core/sesiones/contrasena`: con 204 la bandera se apaga y el cascarón queda libre (el servidor
cierra las otras sesiones y conserva la actual); con 422 muestra un mensaje por código
(`contrasena_actual_incorrecta`, `bloqueo_temporal`, `datos_invalidos`) sin detalles internos. La
largo no se valida en el cliente: hoy el servidor exige más de lo que prevé DEC-085 (4 a 8, con 4p), así que se muestra su mensaje del 422 `datos_invalidos` sin contradecirlo. Un 403 `debe_cambiar_contrasena` en cualquier petición abre esta pantalla (sin el aviso de «sin permiso»). En la reautenticación, un 401 muestra un mensaje de acceso no disponible, no solo de credenciales (sucursal suspendida o de baja).

**Menú por permisos (IT-014).** `SECCIONES` (`cascaron/menu.ts`) es el catálogo de rutas e iconos; una
sección se ve si la sesión tiene algún permiso de su módulo: Venta y Ventas con `ven.`, Caja `pos.`,
Existencias `inv.`, Taller `tal.`, Catálogo `cat.`, Clientes `ter.` y Administración `core.`. Hoy solo
existen permisos de CORE, así que el riel muestra solo Administración (una página provisional); sin
ninguna sección, el estado vacío «Todavía no hay secciones disponibles para tu usuario». Si la consulta
falla, el riel queda vacío y se registra el error (solo el código HTTP). «Ir a» de la paleta sigue al
menú. Ocultar la sección no es la seguridad: el servidor autoriza cada operación.

**Vencimiento sin la cabecera `Date`.** Si la respuesta no trae `Date` no se conoce el desfase del reloj;
un vencimiento de renovación que ya parece pasado espera al menos 60 s
(`ESPERA_MINIMA_VENCIMIENTO_SIN_FECHA_MS`) en lugar de vencer al instante. El 401 de una petición sigue
siendo la vía segura.

**Capas.** `--z-superposicion` (1000, overlay del CDK), `--z-notificacion` (1100) y `--z-bloqueo`
(1200) en `tokens.css`; ningún `z-index` lleva un número (`herramientas/capas.prueba.mjs`).

**Notificaciones (SC-007).** El tiempo se detiene mientras el cursor o el foco están sobre la
notificación y sigue con lo que quedaba al salir. El «+N» se oculta al lector de pantalla y lo
reemplaza «Hay N notificaciones más en espera».

## Reglas que vigila el código

- **Frontera de `ui`** (`eslint.config.mjs`): `ui` no importa de `nucleo`, de la aplicación ni de
  bibliotecas de módulo, ni usa rutas relativas que salgan de `ui`. Lo comprueba `npm run lint` y
  `herramientas/frontera-ui.prueba.mjs`. `ui` tampoco menciona palabras del giro
  (`herramientas/palabras-giro.prueba.mjs`; misma lista que la prueba de arquitectura del servidor).
- **Sin valores sueltos:** ningún color, tamaño ni sombra escrito a mano fuera de `tokens.css`
  (`herramientas/valores-sueltos.prueba.mjs`). Si falta un token, se agrega primero a
  `diseno-interfaz.md` y a `tokens.css` por solicitud de cambio.
- **Iconos decorativos:** cada icono de `ui` declara `aria-hidden="true"` en su plantilla
  (`herramientas/iconos-decorativos.prueba.mjs`); los hexadecimales de 3 y 4 dígitos se detectan
  también en html y ts, donde `#abc` podría ser una referencia de plantilla.
- **Tema antes del primer pintado:** `aplicacion/src/index.html` trae un guion en línea que pone
  `theme-dark` o `theme-light` en `<html>` antes de que arranque Angular, con la misma clave y regla
  que `TemaServicio` (`herramientas/tema-inicial.prueba.mjs`). Si se agrega una política de
  seguridad de contenido, ese guion entra por su hash.
- **Contraste:** los pares de texto de `tokens.css` superan 4.5:1 en claro y oscuro
  (`herramientas/contraste.prueba.mjs`). Si se cambia un color, esa prueba lo revisa.
- **Accesibilidad:** cada componente se prueba con `axe-core` en cada estado. `axe-core` solo es
  dependencia de desarrollo. En jsdom no calcula contraste: eso lo cubre la prueba anterior.
- **Licencias:** `npm run licencias` falla con paquetes GPL, AGPL, LGPL o sin licencia declarada.
- **Sin internet en ejecución:** las fuentes salen de la propia aplicación. `npm run salida` falla si
  la compilación referencia dominios externos o contiene la página de muestra.
- **Tokens fuera del almacenamiento:** `herramientas/almacenamiento.prueba.mjs` falla si `nucleo`
  (salvo el tema) o la aplicación usan `localStorage`, `sessionStorage`, `indexedDB`, cookies o
  caché; una prueba de `SesionServicio` comprueba además que nada se escribe en ellos.
- **Textos de interfaz** en español de México.

## Versiones principales

Angular y CDK 22.3, TypeScript 6.0 (la serie que exige Angular 22), `@lucide/angular` (iconos),
Vitest (ejecutor de pruebas por omisión de Angular) con jsdom, angular-eslint, Prettier y axe-core.
Las versiones exactas están fijadas en `package-lock.json`.

## Fuera de alcance (actualizado en IT-019)

Servir la aplicación desde el servidor de sucursal, trabajador de servicio (PWA), pantallas del POS y de los demás
módulos, y pruebas de punta a punta. Ya existen: la administración de CORE (IT-016), los intentos restantes al
desbloquear y la contraseña temporal (IT-015 e IT-019) y la activación de la PC con par de claves (IT-017; la bandera
`pcConParDeClaves` sigue apagada hasta que el servidor de SYN-001a esté integrado).

## Administración de CORE (IT-016)

Sección `/administracion` (SPEC-CORE-001 §11): usuarios, roles, sucursales y empresa, según los permisos de la sesión
(`core.usuario.administrar`, `core.rol.administrar`, `core.sucursal.administrar`). Una subsección sin permiso no se muestra; el
servidor sigue siendo la autoridad.

- **Cliente de la API:** `AdministracionServicio` (`bibliotecas/nucleo/administracion/`). Una llamada por método, con el contrato de
  `Core.Api/Rutas*.cs`; devuelve `{ ok, valor | error }` y nunca lanza. `errorUi` traduce 404, 409 (versión obsoleta u otra
  transición), 422 por código y 403 a textos fijos; nunca muestra detalles internos.
- **Banderas** (`Entorno.banderas`; desde IT-019 las dos de IT-015 están **encendidas** en `entorno.ts` y `entorno.desarrollo.ts`):
  - `contrasenaInicialGeneradaPorServidor`: el alta no manda contraseña y se muestra la temporal una sola vez; también habilita
    «Restablecer contraseña» en la ficha del usuario.
  - `verificarParaDesbloquear`: el desbloqueo usa `POST /core/sesiones/verificar` y muestra los intentos que quedan.
  - `taller`: **encendida** en los dos entornos (DEC-336, IT-1123), en toda instalación; se apaga con `{"banderas":{"taller":false}}`
    en `banderas.json`. `fis` sigue apagada (DEC-310).
- **La temporal** vive solo en una señal del diálogo y se vacía al cerrarlo (Listo, Esc o fondo); no se guarda en ningún almacenamiento.
- **Política de contraseña (IT-019, DEC-085):** el cliente la muestra como **guía** (de 4 a 8 caracteres, sin el nombre de acceso, no común) y valida el largo antes de enviar el cambio obligatorio; el servidor es la autoridad. Un 422 `contrasena_no_cumple_politica` se explica regla por regla (`largo`, `contiene-usuario`, `comun`, `repetida`), en el alta, el cambio y el restablecimiento. El 422 `alcance_excede_el_propio` tiene su texto. El inicio de sesión no trae `intentosRestantes`; solo `verificar`.
- **Límites conocidos:** la búsqueda de usuarios filtra solo la página que se ve (la ruta no tiene `q`; pedirla al servidor va en la cola del backend); `Idempotency-Key` llega con
  SPEC-CORE-002.

## PC con par de claves (IT-017; SPEC-SYN-001, ADR-016)

Todo esto vive detrás de la bandera `pcConParDeClaves` (apagada en `entorno.ts` y `entorno.desarrollo.ts`). Con ella
apagada la aplicación se comporta como antes: `X-Dispositivo` lleva el token de terminal de desarrollo y no se pide
activación. Para probarla en desarrollo contra el servidor de SYN-001a, cuando exista, se cambia a `true` en
`aplicacion/src/app/entorno.desarrollo.ts` (sin subir el cambio) y se abre la aplicación por `localhost` o por HTTPS.

| Pieza          | Dónde                                                      | Qué hace                                                                                                                                                                      |
| -------------- | ---------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Claves         | `bibliotecas/nucleo/dispositivo/claves.ts`                 | Par ECDSA P-256 con la privada **no extraíble**; exporta la pública como JWK `{ kty, crv, x, y }`; firma el desafío (SHA-256 sobre el UTF-8, P1363, base64url)                |
| Almacén        | `…/almacen-identidad.ts`                                   | IndexedDB, la **única** excepción de almacenamiento: guarda `CryptoKeyPair`, `dispositivoId`, sucursal y tipo. Nada de la sesión                                              |
| Identidad      | `…/dispositivo.servicio.ts`                                | Lee la identidad al arrancar, activa con el código (`POST /syn/activacion`), prueba la posesión (`POST /syn/desafios`, un desafío por intento) y olvida la identidad          |
| Sesión         | `sesion/sesion.servicio.ts`                                | Iniciar y renovar llevan `dispositivo: { id, desafio, firma }`. El 403 trae `motivo` (`suspendida`, `revocada`, `no-reconocida`)                                              |
| Pantallas      | `activar-pc/`, `terminal-no-autorizada/`, `inicio-sesion/` | «Activar esta computadora»; «Activar de nuevo» solo con motivo `revocada` o `no-reconocida` y tras confirmar; con `suspendida` se explica que el administrador debe reactivar |
| Administración | `administracion/pcs/` (`@nucleo/dispositivo`)              | Lista con filtros, registrar, código de un solo uso, suspender, reactivar y revocar (reforzada). La PC propia no ofrece suspender ni revocar                                  |
| Central        | `cascaron/` + `CentralServicio`                            | `GET /syn/estado` cada minuto; «Central no configurado» sin alarma                                                                                                            |
| Guardias       | `guardias/guardias.ts`                                     | Secciones por prefijo de permiso (`guardiaDeSeccion`) y subsecciones por permiso exacto (`guardiaDePermiso`); esperan a que lleguen los permisos                              |

`herramientas/almacenamiento.mjs` permite `indexedDB` solo en `almacen-identidad.ts` y sigue prohibiendo
`localStorage`, `sessionStorage`, cookies y caché en todo el código, incluido ese archivo.

## SPEC-CORE-002 en la interfaz (IT-020)

Todo vive detrás de la bandera `core002` (apagada en `entorno.ts` y `entorno.desarrollo.ts`; la vigila `herramientas/banderas.prueba.mjs`). Con
ella apagada nada cambia: el interceptor del 428 no actúa, no hay subsecciones nuevas ni indicador de respaldo. Se construyó contra §5.1 de
`SPEC-CORE-002` con HTTP simulado; se enciende cuando el servidor de CORE-002 exista (para probarla en desarrollo, cámbiala a `true` en
`entorno.desarrollo.ts` sin subir el cambio).

| Pieza               | Dónde                                                                                                                               | Qué hace                                                                                                                                                                                                                                                                       |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Idempotencia        | `bibliotecas/nucleo/idempotencia/` (`@nucleo`)                                                                                      | `IntentoLogico`: una clave `Idempotency-Key` por intento; el reintento (red, 5xx) la reutiliza, otro cuerpo u otra operación usa una nueva, y el 422 `cuerpo_distinto` se reenvía una vez con clave nueva. Guarda una huella del cuerpo, no el cuerpo. Lista para venta y caja |
| 428                 | `bibliotecas/nucleo/autorizacion/autorizacion.interceptor.ts` (`@nucleo`)                                                           | Con `core002`, abre el diálogo ante un 428 de cualquier módulo y reenvía con `autorizacionId` y la **misma** clave. Va por fuera del interceptor de sesión. Tope de 3 rondas                                                                                                   |
| Diálogo             | `aplicacion/src/app/autorizacion/`                                                                                                  | «Autorizar aquí» (credenciales del autorizador, sin cerrar la sesión del solicitante) o «Esperar a otra persona». Se carga con `import()` en el primer 428 (`presentador.ts` es lo único en el paquete inicial). Las credenciales se borran al enviar, ante error y al cerrar  |
| 401 del autorizador | `sesion/credenciales-de-tercero.ts` + `sesion.interceptor.ts`                                                                       | Un 401 uniforme de unas credenciales de tercero no renueva ni cierra la sesión del solicitante                                                                                                                                                                                 |
| Servicios           | `bibliotecas/nucleo/control/`, `…/autorizacion/autorizaciones.servicio.ts`, `…/archivos/` (`@nucleo/control`, solo código diferido) | Un método por ruta de §5.1; las escrituras llevan `Idempotency-Key`; la bitácora solo tiene lectura                                                                                                                                                                            |
| Pantallas           | `aplicacion/src/app/administracion/{autorizaciones,bitacora,parametros,catalogos,series,modulos}/`                                  | Subsecciones de Administración con su permiso (`core.bitacora.consultar`, `core.parametro.editar`, `core.folio.administrar`, `core.modulo.habilitar`; la bandeja, cualquier permiso `*.autorizar`)                                                                             |
| Respaldo            | `cascaron/indicador-respaldo.ts`                                                                                                    | Semáforo con texto en la barra superior para `core.respaldo.consultar`; al abrir y cada 15 minutos; sin dato si la consulta falla                                                                                                                                              |
| Archivos            | `aplicacion/src/app/archivos/carga-archivo.ts` + `ArchivosServicio`                                                                 | `<app-carga-archivo entidad="…" [entidadId]="…" (subido)="…" />`: valida JPG, PNG y PDF de hasta 10 MB (valores de prueba) antes de subir                                                                                                                                      |

Un prefijo de sección que empieza con `*` es un sufijo (`*.autorizar`): así quien solo puede autorizar entra a Administración, a la bandeja.

## TER y CAT en la interfaz (IT-024)

Pantallas de SPEC-TER-001 y SPEC-CAT-001 (§5.1, con DEC-115 y DEC-116), detrás de la bandera `terCat` (apagada en los dos entornos hasta que el servidor de IT-023 esté integrado; la protege `herramientas/banderas.prueba.mjs` como texto). Apagada, `/clientes` y `/catalogo` siguen siendo la pantalla pendiente (`coincideConBandera`, `canMatch`). El 428 del precio bajo el costo usa el diálogo de IT-020 y por eso necesita también `core002`.

- Servicios: `@nucleo/terceros` y `@nucleo/catalogo` (solo desde código diferido; `bundle-inicial.prueba.mjs` lo vigila). Toda escritura lleva `Idempotency-Key` con un `IntentoLogico`; los errores conservan su cuerpo (`ErrorDeApi.cuerpo`).
- Pantallas: `aplicacion/src/app/terceros/` (terceros, ficha con pestañas, unidades), `catalogo/` (conceptos, clasificaciones, listas, precios, cambio masivo, importación) y `ter-cat/` (rutas, permisos, marco de subsecciones).
- Cambio masivo e importación: la simulación previa es obligatoria; «Aplicar» solo se habilita tras simular los mismos datos.
- Producción (IT-024): `pcConParDeClaves` y `core002` encendidas; desarrollo: `core002` encendida y `pcConParDeClaves` apagada.

## Cierre de TER y CAT en la interfaz (IT-029; DEC-125)

Las condiciones C1 a C6 del aprobador de la ola IT-023 a IT-027, en las pantallas. Mismo contrato que IT-028 (servidor); la bandera sigue siendo `terCat`.

- **C1:** `terceros/clasificaciones-ter.ts`, en `/clientes/clasificaciones`: clasificaciones de clientes (`ter.tercero.editar`) y tipos de unidad (`ter.unidad.administrar`). El formulario de unidad sin tipos lleva ahí (`?vista=tipos`).
- **Autorización recordada (IT-052):** si el reenvío autorizado pierde su respuesta (corte de red), la pantalla repite el cuerpo original con la misma `Idempotency-Key`; `AutorizacionesRecordadas` (`autorizacion/autorizaciones-recordadas.ts`) la vuelve a adjuntar para que el servidor no vea otros datos (409). Solo en memoria, por clave, método y ruta; se olvida al terminar la operación, al cerrar sesión o al entrar otra persona, y guarda 20 como máximo (la más vieja sale). Si la recordada ya no vale (422 `core.autorizacion.no_valida`: vencida o usada por otra persona) se olvida y se ofrece volver a pedir, con una clave nueva: la operación vieja nunca se aplicó, no se duplica.
- **C2:** el mensaje del 428 y el diálogo dicen que, tras esperar a otra persona, se vuelve a guardar con los mismos datos; la repetición viaja sin `autorizacionId` y el servidor usa la autorización aprobada.
- **C3:** la tabla de precios muestra código y nombre del producto. El precio solo trae `conceptoId`: se pide cada concepto una vez (de seis en seis). Si el servidor agrega `concepto` al precio, se usa sin pedir nada.
- **C4:** `GET /core/sesiones/permisos` trae `modulosDeLaPc` (`SesionServicio.modulosDeLaPc`; sin el dato, todos). El menú, la paleta y `guardiaDeSeccion` lo siguen; por la dirección, `/modulo-no-admitido` dice que **esta PC** no abre el módulo. El 403 `syn.dispositivo.modulo_no_admitido` tiene su mensaje. Una lista con error ya no pinta «todavía no hay datos».
- **C5:** importación con «Descargar plantilla» (`GET /cat/importaciones/plantilla`), columnas explicadas y solo `.csv` (cómo guardarlo desde Excel).
- **C6:** `catalogo/impuestos.ts` y asignación en el formulario del concepto; `catalogo/margenes.ts` (solo con `cat.costo.consultar`: sin él no se ofrece, no se pide ni se envía); imágenes (`cat_concepto`) y equivalencias en paneles del concepto; documentos del tercero (`ter_tercero`, solo con `ter.tercero.editar`) en su ficha. Archivos: `archivos/archivos-de-entidad.ts`.
- Lista nueva: propone «precios con impuesto» de la empresa si quien abre puede leerlo (`core.sucursal.administrar`); si no, no manda el campo y la empresa decide. Cambiarlo en una lista con precios pide confirmar.
- Menores: el respaldo se consulta al terminar el primer cambio de contraseña; la autorización se dice en palabras (`administracion/compartido/acciones.ts`); el historial del concepto muestra nombres; al cerrar sesión la dirección vuelve al inicio; el rótulo del menú se parte con guion.

## Versión nueva con la aplicación abierta (IT-035, H4)

Si se publica una versión mientras una pestaña sigue abierta, los fragmentos viejos ya no existen. `ActualizacionServicio` (en `bibliotecas/nucleo/actualizacion/`) lo detecta en el router y en el manejador global de errores: el cascarón avisa «Hay una versión nueva» y ofrece «Recargar». Nunca recarga solo; con una captura abierta pregunta antes. El diario de cobros vive en `localStorage` y no se toca.

### Recorrido de devoluciones y comprobación de botones (IT-054, parte 2)

`node herramientas/recorrido/recorrido.mjs devoluciones` cubre A a H de SPEC-VEN-003 (cancelar, devolver con tarjeta y efectivo, saldo a favor y su aplicación, crédito abonado, pieza dañada, corte de red al reembolsar, dos cajeros a la vez, corte de caja). El servidor no ordena los pagos de un mismo cobro: el guion no supone cuántos renglones de reembolso salen. El segundo cajero de G recibe el rechazo (409, versión) antes de que se pida autorización.
Todos los recorridos comprueban, en cada captura (`sinBotonesTapados` en `navegador/lib.mjs`), que ningún botón visible quede fuera de la ventana por los lados ni tapado a 1280×720. Una columna de acciones cortada se corrige con el `peso` de la columna (la fila es de alto fijo: no se parte en renglones).

**Corte de red con archivo (IT-054).** El guion de automotriz corta la respuesta con el protocolo del navegador (`Fetch.failRequest` en la etapa de respuesta): el servidor recibe la carga completa y la respuesta se pierde. No uses `route.fetch` para eso: Playwright no reenvía el contenido de los archivos de un formulario y el «reintento» daría un 422 falso. El reintento con la misma clave y otro `boundary` recibe lo guardado (el filtro de idempotencia resume el multiparte con el separador sustituido; `IdempotenciaMiddleware.Resumir`). El panel de recibir mercancía usa `tabla-recibiendo` y el de devolución `tabla-devolucion` para no desplazarse de lado a 1280 px.

## La aplicación abre sin el servidor (IT-615; SPEC-SYN-005 T-01, ADR-015 punto 6)

- `aplicacion/public/sw.js` es un trabajador de servicio escrito a mano (sin `@angular/service-worker`). `npm run build` corre al final `herramientas/precarga.mjs`, que escribe `precarga.json` (todos los archivos de la salida, también los de carga diferida, y la huella del contenido) y sella `sw.js` con esa huella.
- Al instalar guarda la lista completa o nada en la caché `aplicacion-<huella>`; al activar borra las anteriores. Una versión nueva entra cuando se cierran todas las pestañas (sin `skipWaiting`).
- Navegación: primero la red; si falla, tarda más de 5 s o responde 5xx, el `index.html` guardado. Archivos de la lista: primero la caché. Nunca toca `/api`, escrituras ni otros orígenes, y no guarda nada en ejecución. `banderas.json` no se guarda: sin servidor valen las banderas compiladas.
- `main.ts` lo registra fuera de modo desarrollo, al terminar de cargar; si falla, la aplicación arranca igual.
- **Requisito:** el navegador solo lo instala con HTTPS y certificado confiable, o en `localhost`. Sin eso la aplicación funciona igual, pero no abre sin el servidor.
- Fuera de esta parte: ofrecer «entrar en emergencia», detectar el servidor caído, cambiar la dirección de la API y la sesión de emergencia.
