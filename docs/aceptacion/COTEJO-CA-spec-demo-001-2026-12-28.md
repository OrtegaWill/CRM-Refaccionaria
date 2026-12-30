# Cotejo de SPEC-DEMO-001 (§8, §7.2, §5 y §10) contra las pruebas de la demostración

Acta de **solo lectura**: no se instaló ni se corrió ninguna prueba; los veredictos salen de leer las pruebas, los guiones y los flujos en `main` (`0056e8e6a`). «Cubierta» significa que existe la aserción y que un flujo de la CI la ejecuta, no que se haya visto pasar esa aserción. Hecha en `win-claude` el 2026-12-28. Spec: `refaccionarias-platform/docs/08-specifications/administracion/SPEC-DEMO-001-instalacion-de-demostracion.md` (Aprobada para D1 a D4).

## 0. Cómo leer

| Sigla | Archivo |
|---|---|
| W | `refaccionarias-platform/instalador/demo/pruebas/probar-demo-windows.ps1` |
| L | `refaccionarias-platform/instalador/demo/pruebas/probar-demo-linux.sh` |
| PW / PL | `refaccionarias-platform/instalador/pruebas/probar-modos-paquete-demo-windows.ps1` / `…-linux.sh` |
| MW / ML | `refaccionarias-platform/instalador/pruebas/probar-modos-windows.ps1` / `…-linux.sh` |
| GM | `refaccionarias-platform/src/backend/herramientas-demo/GeneradorDemo.Pruebas/GeneracionDeMaestrosPruebas.cs` |
| HR, PH | `…/GeneradorDemo.Pruebas/Historial/HistorialReducidoPruebas.cs`, `…/Historial/PantallasDelHistorialPruebas.cs` |
| PD | `…/GeneradorDemo.Pruebas/PantallasConDatosPruebas.cs` |
| RC | `…/GeneradorDemo.Pruebas/Validacion/ReglasDeConsistenciaPruebas.cs` |
| PP | `…/herramientas-demo/PreparadorDemo.Pruebas/PreparadorPruebas.cs` |

Columna **CI**:

- **Demo**: `.github/workflows/instalador-demo.yml` (Linux; Windows PowerShell 5.1 y 7 fuera de borrador). Solo corre si cambia `instalador/**` o el propio flujo. Instala con un **volcado de prueba** (instalación real con una organización, sin el generador) y un **preparador simulado**.
- **Herr**: trabajo `herramientas-demo` de `backend.yml` (Ubuntu): si cambia `herramientas-demo/**`, la solución o lo común; en `push` a `main` y a diario. El historial que prueba es **reducido** (7 días, 80 productos).
- **Inst**: `instalador.yml` (ML en Linux; MW en Windows 5.1).
- **Manual**: trabajos `demo-regenerada` y `demo-regenerada-windows` de `instalador.yml`, solo `workflow_dispatch` (`:309-370`). Es lo único que genera los 75 días y los instala (PL, PW). Hay corridas en verde del 2026-12-28 en ramas (p. ej. 52358917340 y 52377493568).

Veredictos: **Cubierta**, **Parcial**, **Solo Linux**, **Sin prueba**.

## 1. Criterios de aceptación (§8)

Resumen: 13 criterios; 3 cubiertos (uno documental), 9 parciales, 1 sin prueba.

| AC | Aserción (`archivo:línea`) | CI | Veredicto y porqué |
|---|---|---|---|
| 01 Solo lo implementado | HR`:130` `fis_comprobante` = 0; HR`:131` `tal_orden` = un día por orden (§2 bis) | Herr | **Parcial**: ninguna aserción sobre `fis_cola`; el cotejo contra `inventario-funcional.md` §4 es revisión manual |
| 02 Volúmenes | GM`:71-81` maestros con volumen completo (15 usuarios, 603 conceptos, 52 terceros, almacenes, cajas, etapas); HR`:115-141` conteos del historial reducido | Herr | **Parcial**: nada exige los mínimos de §4 para 75 días (≈900 ventas, 40 compras con ≥10 parciales, ≈60 devoluciones, ≥5 cortes con diferencia, 20 prospectos, 15 oportunidades, ≥200 aplicaciones) ni agotados, bajo mínimo, inactivos y alto valor. El validador no tiene regla de volumen |
| 03 Catálogos poblados y visibles | GM`:197-200` RC-17 sin violaciones; PH`:26-34` cada tabla exigida tiene filas; PD`:62-73` | Herr | **Parcial**: se comprueban filas en tablas, no que cada pantalla con bandera encendida liste algo (no hay recorrido con navegador) |
| 04 Consistencia | HR`:142-145` `validar` = 0 violaciones y `verificar-datos` = PASA; negativas de las reglas RC en RC`:286-460`; W`:134` y L`:156` `verificar-datos: PASA` al instalar | Herr, Demo | **Cubierta** (con 7 días; con 75, solo en Manual, donde `regenerar-demo.sh:93` corta si hay violaciones) |
| 05 Fechas | HR`:151-152` primera y última `fecha_local`; HR`:155-161` sin fecha real en ventas, pagos, turnos y movimientos; GM`:127-134` maestros en el día 0; RC`:350-360` | Herr | **Parcial**: compras, devoluciones, cotizaciones, órdenes de taller y CRM no se revisan (RC-11 tampoco: `ReglasDeConsistencia.cs:314-325`) |
| 06 Restaurable | W`:129-135`, L`:152-156` instalación limpia, código 0 y `verificar-datos: PASA`; PL`:36-37`, PW`:45-46` con el paquete generado | Demo; Manual | **Parcial**: la CI automática carga un volcado sustituto; el volcado **generado** solo se restaura a mano |
| 07 Instalación desde cero | W`:133` código 0, W`:141-150`; L`:155`, L`:163-172` contraseña y código en pantalla y ausentes de registro, configuración, procesos (y `journalctl`); PP`:181-226` | Demo, Herr | **Parcial**: nadie afirma que se muestre la **URL**; «una sola vez» solo se cuenta para la contraseña (W`:143`, L`:165`): el código no se cuenta, aunque el mensaje de L`:166` dice «la contraseña y el código» |
| 08 Protección | W`:97-122`, `:153-154`; L`:111-127`, `:177-178` | Demo | **Parcial**: ver §2 |
| 09 Flujos de punta a punta en la demo instalada | — | — | **Sin prueba** automática. HR recorre los flujos por las rutas reales **en proceso**, no sobre una instalación. Única evidencia: recorrido manual por API en Linux (`docs/Demo-BD/reporte-validacion.md`, 2026-12-08) |
| 10 Sin secretos ni datos reales | HR`:224-227` manifiesto; HR`:238` volcado sin los secretos de la corrida; GM`:179-183` registro y salida; W`:146-148`, L`:168-172`; `secretos.yml` sobre los commits | Herr, Demo | **Parcial**: la «búsqueda de nombres del cliente vacía» no tiene prueba (y los nombres no pueden ir al repositorio). `probar-modos-empaquetar-secretos.sh` (detector de `empaquetar-demo.sh`) **no lo ejecuta ningún flujo** |
| 11 Reproducible | HR`:180-188` mismas 7 claves de `conteos.json` y mismos totales por día; HR`:192-199` reanudar | Herr | **Parcial**: no se compara `conteos.json` completo, como pide el criterio; solo 7 días |
| 12 Versión | W`:111-115`, L`:131-138` otra `huellaMigraciones`: código 3 sin cambiar nada | Demo | **Cubierta** (la negativa equivalente de `empaquetar-demo.sh:46-47` no tiene prueba) |
| 13 Reporte | `docs/Demo-BD/reporte-validacion.md` | — | **Cubierta** como documento, no como prueba. Fechado el 2026-12-08: dice `tal_orden` = 0 y taller apagado, anterior a §2 bis |

## 2. Negativas de §7.2 (detalle de AC-DEMO-08)

| Caso | Aserción | Veredicto |
|---|---|---|
| Base sin `demo_` | W`:98`; L`:112`; PP`:263-276` | Cubierta |
| Base con tablas y sin marca demo (modo 3: base no vacía) | ML`:127-139` (función extraída de `instalar.sh`, con la clasificación simulada). En las herramientas: GM`:265-290`, `:382-390`; PP`:279-295` | **Solo Linux**: la rama de `windows/instalar.ps1` para el modo 3 sobre base con datos no tiene prueba |
| Carpeta cuya configuración tiene una base que no es `demo_` | W`:104-106`; L`:115-116` | Cubierta |
| Carpeta o servicio de producción por omisión (y normalizados) | W`:99-101`; L`:113-114`, `:117-118` | Cubierta |
| Otra instalación sin `--junto-a-otra-instalacion` | W`:153`; L`:177` | Cubierta |
| Con esa opción, coexiste sin tocar la otra | Solo la negativa de carpeta ya instalada (W`:154`, L`:178`) | **Sin prueba** de una instalación correcta junto a otra |
| Puerto ocupado | W`:107-109`; L`:124-127` (solo HTTPS) | **Parcial**: el puerto del MySQL propio ocupado (`demo-comun.ps1:74`, `demo-comun.sh:107`) no se prueba |
| «Sin cambiar nada» | W`:78-81` (nombres de `C:\`, servicios y puertos); L`:40` (`/opt` y systemd a 3 niveles, puertos) | Parcial en Windows: no mira el contenido de ninguna carpeta |
| Requisitos (administrador, sistema, 2 GB) y manifiesto (formato, sin `versionGenerador`, sin administrador activo) | — | Sin prueba (fuera de la lista literal de §7.2) |

## 3. Escenarios (§5)

`HR:202-212` exige por nombre siete escenarios y `cumple = true` en todos los registrados. Resumen: 13 filas; 7 cubiertas, 5 parciales, 1 sin prueba.

| Escenario | Aserción | Veredicto |
|---|---|---|
| Agotado / bajo mínimo | HR`:206`, `:211` | Parcial: nadie comprueba que aparezca en resurtido ni el bajo mínimo |
| Inactivo; Descuento (el mayor); Usuario inactivo; Dispositivo no autorizado; Idempotencia | HR`:206-211` (`Historial/Escenarios.cs:39-66`, `:79-92`, `:104-130`) | Cubiertas (5) |
| Operación sin permiso | HR`:206-211` (403) | Parcial: no se afirma que quede en bitácora («403 registrado») |
| Varios métodos de pago | HR`:172-174` pagos = total | Parcial: ninguna aserción de que exista una venta con dos formas de pago |
| Devolución parcial y total; Operación cancelada | HR`:123` suma `ven_devolucion` + `ven_cancelacion` | Parciales (2): la suma no distingue parcial, total ni cancelada |
| Compra con recepción parcial | HR`:119-120` | Cubierta |
| Diferencia en corte | HR`:118` un corte con diferencia autorizada | Cubierta |
| Caja cerrada / día anterior | `docs/Demo-BD/escenarios.md:14`: **no se genera** (choca con R3 y RC-08). La regla la prueba el producto (`Pruebas/Integracion/Caja/CobroPruebas.cs:290`) | **Sin prueba** en la demo; la spec §5 sigue pidiéndolo |

## 4. Mutaciones de §10

No se corrieron: se anota si hay una aserción que debería matarlas.

| M | Aserción | Veredicto |
|---|---|---|
| M1 base sin `demo_` (D1) | GM`:293-309` | Cubierta |
| M2 contraseña o llave en `generacion.log` | GM`:175-186` | Parcial: las llaves privadas de las PC no se registran como secreto (`Secretos.Agregar` solo recibe contraseñas, fichas y códigos) |
| M3 repetir crea duplicados | GM`:154-172`; PD`:58-66` | Cubierta |
| M4 saldo ≠ movimientos; M5 pagos ≠ total | RC`:288-292`; RC`:303-310` | Cubiertas |
| M6 reloj real | HR`:149-162`; RC`:350-360` | Cubierta |
| M7 base sin `demo_` (D3); M8 carpeta de producción | W`:98-106`; L`:112-117`; PP`:263-276` | Cubiertas |
| M9 contraseñas en el registro | W`:146-148`; L`:168-172`; PP`:181-226` | Cubierta |
| M10 otra `huellaMigraciones` | W`:112-115`; L`:131-138` | Cubierta |

## 5. Huecos principales y ficha sugerida

| Hueco | Ficha sugerida | Mutación que debería morir |
|---|---|---|
| H1 (AC-09) nada recorre la demo instalada | Recorrido por API (turno, venta, devolución, compra, ajuste, corte, reportes) sobre la instalación de `probar-modos-paquete-demo-*` | Un volcado que deje a un rol sin permiso de cobrar |
| H2 (AC-06 y enmienda DEC-257) `instalar --modo 3` con paquete demo, marca `tipo=demo` en Windows y volcado generado: solo a mano | Correr `demo-regenerada*` en la corrida diaria, o exigirlo antes de liberar; afirmar la marca en W | No pasar los parámetros al envoltorio en `instalar.ps1`; no marcar `demo` |
| H3 (AC-10) el detector de secretos del empaquetado no corre en la CI | Agregar `probar-modos-empaquetar-secretos.sh` a `instalador-demo.yml` | Excluir todo `catalogosSat` del escaneo |
| H4 (§7.2) base con datos en Windows | Caso en MW equivalente a ML`:127-139` | Quitar la condición del modo 3 en `Comprobar-BaseElegida` |
| H5 (AC-07) URL y código | Afirmar la URL y contar el código en W y L | Imprimir dos veces el código; quitar la línea `URL:` |
| H6 (§7.2) puerto de MySQL ocupado y coexistencia | Dos casos en W y L | Quitar la segunda `Puerto-Ocupado` |
| H7 (AC-02, AC-11) volúmenes y reproducibilidad completos | Regla de volumen en `validar` y comparación de `conteos.json` entero | Generar 10 ventas al día en lugar del volumen pedido |
| H8 (AC-05, §5, M2) fechas, escenarios y llaves | Ampliar HR (compras, devoluciones, taller; cancelada y parcial/total por separado) y registrar las llaves como secreto en GM | Fechar una compra con el reloj real; escribir la llave en `generacion.log` |

**Texto de la spec desactualizado o distinto de lo construido** (decide el coordinador si va enmienda): §4 dice 9 usuarios y con el taller son 15; §5 pide el escenario «Caja cerrada / día anterior» que no se genera.

## 6. Notas

- No se revisó `FacturacionEnElSandboxPruebas.cs` (IT-591): la facturación de la demo no está en §8.
- No se cambió ninguna prueba, la especificación ni los flujos.
