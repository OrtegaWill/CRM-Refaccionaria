# Reporte de validación de la demostración (IT-446, D4)

Fecha: 2026-12-08. Clon de `origin/main` en `a83b5f5b`. Revisor (sesión distinta de la que programó). No se modificó código de producto. Sin secretos ni datos reales: contraseñas y códigos no se copian aquí.

## Resumen
- **Ejecutadas y aprobadas:** AC-DEMO-01, 02 (volúmenes confirmados), 04, 05, 06 (Linux), 07, 08, 09 (por API), 10, 11, 12, 13.
- **Aprobada con observación:** AC-DEMO-02 (compras 38 de 40 de la propuesta; ver abajo) y AC-DEMO-03 (por API, sin navegador).
- **Fallidas:** ninguna.
- **Pendientes (no ejecutadas aquí):** Windows (solo CI), recorrido con navegador real, Docker como entorno de instalación.

## Ejecución
1. `instalador/demo/regenerar-demo.sh --semilla 1 --fin 2026-12-08 --version 1.0.0-demo --rids linux-x64 --salida <carpeta propia>`: terminó con código 0 (unos 8 min; compila, MySQL de trabajo en Compose propio que se borra, generar, validar, volcar, empaquetar). Se omitió `win-x64`.
2. Instalación limpia en este servidor Linux (systemd), carpeta `/opt/val446-demo`, servicio propio, puertos 8461 y 3461, base `demo_val446`. Se instaló con `instalar-demo.sh`, código 0; después `desinstalar.sh --borrar-todo` y se cerró la regla de cortafuegos que abrió el instalador. No se usó contenedor Docker: el instalador necesita systemd (hay Docker, pero solo se usó para el MySQL de trabajo del generador).
3. Recorrido por la API real con HTTPS y la autoridad local de la instalación. La PC se activó con el código mostrado al instalar (`POST /syn/activacion`, 201), con una llave ECDSA P-256 propia en memoria; sesión con desafío firmado; cambio de contraseña temporal obligatorio.

## Tabla de criterios
| AC | Resultado | Evidencia (comando / salida, 2026-12-08) |
|---|---|---|
| 01 | PASA | SQL en la base instalada: `fis_comprobante`=0, `fis_cola`=0, `tal_orden`=0 (también en `conteos.json`). |
| 02 | PASA con observación | `conteos.json`: 600 productos, 41 clientes (40 + público en general), 8 proveedores, 9 usuarios, 75 días (lo confirmado). Los demás ≥ §4: devoluciones+cancelaciones 75 ≥ 60, parciales 13 ≥ 10, cortes con diferencia 5 ≥ 5, 20 prospectos, 15 oportunidades, 240 aplicaciones ≥ 200, 12 inactivos ≥ 10. **Por debajo de la propuesta:** 38 compras (propuesta 40) y 848 ventas (propuesta ~900). Agotados: 8 con existencia total 0, 44 en el almacén de venta (Piso); el criterio ≥ 15 solo se cumple con la segunda lectura. Coordinador decide si importa. |
| 03 | PASA (API) | Con sesión: listas no vacías de conceptos (588 activos), categorías, marcas, listas de precio, clientes, proveedores, ventas, compras, turnos, cajas, almacenes, saldos, ajustes, traspasos, conteos, pagos a proveedor, abonos, oportunidades, etapas, usuarios, roles, devoluciones. `/crm/tareas` da 37 al vendedor (por persona). Sin navegador: lo visual queda pendiente. |
| 04 | PASA | `validar`: `Violaciones: 0 en 121 reglas; verificar-datos: PASA`. En la instalación: `verificar-datos: PASA`. |
| 05 | PASA | `min/max(fecha_local)` de ventas = 2026-09-25 / 2026-12-08 = `historial.desde/hasta`. Observación: como la fecha de generación es hoy, no se distingue por fecha; las marcas de tiempo de la última jornada (hasta 23:47 UTC) son del reloj simulado y quedan después del momento real de la generación (12:57 UTC). |
| 06 | PASA (Linux) / pendiente (Windows) | Linux: instalación limpia cargó el volcado y `verificar-datos: PASA`; `GET /api/v1/core/salud` = `ok`. Windows: `gh run list --workflow instalador-demo.yml`: último run en main 48026441674 success (merge #286, IT-445); **no hay run de instalador-demo posterior** a #290 y #291, así que el paquete con el preparador real no se vio en Windows. |
| 07 | PASA | Instalador con código 0; mostró URL, tabla de 8 contraseñas temporales, código de la PC y huella una sola vez (cada valor aparece 1 vez en la salida). Búsqueda de cada contraseña y del código en `registro/`, `configuracion/`, `secretos/`, lista de procesos muestreada cada 0,3 s durante la instalación y `journalctl`: 0 coincidencias. El registro dice `preparador: contraseñas asignadas (no se registran)`. |
| 08 | PASA | `probar-demo-linux.sh --solo-negativas`, código 0: 10 casos de §7.2 (sin `demo_`, carpeta y servicio de producción, carpeta con base no DEMO, `//opt//plataforma/.`, `//`, `/etc`, `/root`, servicio existente, puerto ocupado) se niegan con código 3 y no cambian nada. Con el paquete real: segunda demo sin `--junto-a-otra-instalacion` = código 3, «No se cambió nada». |
| 09 | PASA (API) | Sobre la demo instalada, con cajero, gerente, administrador, comprador y almacenista: abrir turno 201; calcular precios y vender con tarjeta + efectivo 201; calcular y devolver con autorización del gerente 201; comprar 201; recibir 201; ajustar (solicitud 201, autorización del administrador 200); kardex 200 (venta, merma, compra, ajuste); corte 428 → autorización → 201 con esperado = declarado, diferencia 0; turno `cerrado`; reportes ventas, cortes, cobros, devoluciones, existencias, kardex-resumido, por-agotarse, cartera y más-vendidos 200 con totales coherentes. Sin navegador ni Playwright. Observación: el primer corte pidió autorización con `valorSolicitado` 0,0 tras un arqueo ciego con diferencia; la causa no se investigó. |
| 10 | PASA | Sin `.env` ni `.pem/.pfx/.p12` versionados (solo `.env.ejemplo`, valores ficticios). Una única cabecera PEM en el repositorio, en una aserción de prueba. 0 coincidencias de JWT, AKIA o `ghp_`. Volcado (18,5 MB), manifiesto, `generacion.log`, `validacion.*` y registros: 0 coincidencias con las contraseñas y el código reales de la corrida y 0 patrones PEM/JWT/clave. Un solo RFC (`XAXX010101000`); proveedores y clientes con identificadores `DEMO…FICT`; 0 correos; todos los nombres empiezan con «DEMO» (salvo «Público en general»). Gitleaks local no está instalado: el flujo `secretos` de la CI pasó en main (run 48061514820, `a83b5f5b`). No se buscaron nombres reales del cliente (no se conocen aquí). |
| 11 | PASA | Dos corridas completas de `regenerar-demo.sh` con semilla 1 y fecha 2026-12-08: `conteos.json` idéntico (misma suma) y `historial.json` idéntico. Ambos volcados cargados en bases propias: totales por día (documentos, total, pagado, devuelto, 75 días) idénticos (misma suma `a6c4f922…`); 848 ventas, total 1 932 170,60 y 27 567 unidades movidas en las dos. |
| 12 | PASA | Paquete real copiado con `huellaMigraciones` = ceros y `HUELLA` recalculada: «la huella de las migraciones del manifiesto no es la de este paquete», código 3, «No se cambió nada». También: volcado alterado y paquete alterado se niegan (prueba de AC-08). |
| 13 | PASA | Este documento. |

## Limitaciones
Windows y navegador real sin ejecutar; instalación en el servidor con systemd (no contenedor); solo el RID `linux-x64`; el instalador abre una regla de cortafuegos que no cierra al desinstalar (lo avisa; se cerró a mano); gitleaks solo por CI; los límites de §11 de la especificación (bitácora con fecha real, sin CFDI, taller apagado, historia hasta la fecha de generación).

## Hallazgos menores (no bloquean; no se corrigió nada)
1. Compras 38 y ventas 848 por debajo de la propuesta de §4 (40 y ~900); agotados 8 en total (44 en Piso).
2. `herramientas-demo/LEEME.md` dice que el preparador es «esqueleto» y `guia-instalacion-demo.md` que el preparador real está pendiente; ya está fusionado.
3. Marcas de tiempo de la última jornada posteriores al momento real de generación.
4. Corte con autorización pedida con valor 0,0 tras un arqueo con diferencia. **Aclarado por el coordinador (2026-12-08, lectura del código, sin ejecutar):** no es defecto del producto. El corte ciego del cajero (DEC-153, `Cortes.cs`) genera una solicitud reservada y el 428 no lleva `valorSolicitado` (`ManejoErroresMiddleware`, `Autorizaciones.Ocultar`); lo ve quien autoriza (gerente). El recorrido leyó un campo ausente como 0. Para repetirlo: leer el valor con la sesión del gerente y tratar un campo ausente como «oculto».

Limpieza: instalación desinstalada, bases de comparación borradas, regla de cortafuegos cerrada, sin contenedores ni procesos propios.
