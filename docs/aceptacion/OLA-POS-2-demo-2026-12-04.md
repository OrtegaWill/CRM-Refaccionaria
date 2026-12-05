# Ola POS 2 — Demostración D3 (pasos 1 a 6 del acta `OLA-POS-2-2026-12-04.md`)

- **Fecha:** 2026-12-04, 23:36 a 23:41 (CST). **Versión:** `origin/main` en `5bfc7de0`, worktree separado `/root/wt/demo-pos-2`, sin cambios ni commits.
- **Quién:** agente aprobador. **No es aceptación:** la aceptación final sigue pendiente de Ortega y del representante del cliente de validación.
- **Entorno:** servidor de sucursal compilado en Release (puerto propio 18947), base propia `demo_pos2_d3` en el MySQL compartido (borrada al terminar, con sus dos cuentas), copia de la aplicación con las banderas del recorrido, navegador Chromium real en el contenedor de Playwright 1.56 (imagen ya presente). Carga del servidor entre 3.9 y 8.3 durante la corrida.
- **Datos:** ficticios, sembrados con `herramientas/recorrido/sembrar.mjs` y `devoluciones.mjs` (`preparar`): pieza `BAL-001` a 116.00, caja C1, cajero y supervisor inventados.
- **Cómo:** guion de navegador propio (en el área temporal del agente, fuera del repositorio) que opera la pantalla con teclado y clics. «Servidor detenido» (paso 3) es el proceso real detenido y vuelto a arrancar; «red cortada» (pasos 4 a 6) es la petición que llega al servidor y cuya respuesta se pierde (o la lectura que no llega), provocado en el navegador.
- **Corridas:** dos. La primera falló en el paso 3 por el guion (buscaba una pieza con el servidor apagado) y dejó los pasos 4 a 6 sin servidor; se corrigió el guion, no el producto. Este reporte es de la segunda, completa.

## Resultado por paso

| Paso | Hallazgo | Resultado | Evidencia observada |
|---|---|---|---|
| 1 | Turno con 500.00 | **Pasa** | Fondo en pantalla `$500.00` |
| 1 | A2 foco | **Pasa** | Al entrar a Venta el foco está en «Buscar producto»; tras agregar `BAL-001` y quitarla, vuelve a «Buscar producto» |
| 2 | A1 cantidad `2,5` | **Pasa** | Cobrar, «Dejar pendiente de cobro» y «Vender a crédito» deshabilitados; el campo dice «Escribe el número con punto decimal…». «En espera» (F8) se ve habilitado, pero al pulsarlo no guarda: el ticket sigue y dice «Corrige las cantidades marcadas antes de continuar» |
| 2 | A1 cotización | **No ejecutado** | El botón «Guardar como cotización» no aparece para el cajero de la siembra (sin permiso o bandera); queda cubierto solo por la prueba unitaria |
| 2 | A1 crédito | Pasa, no concluyente | Ya estaba deshabilitado por «Público en general»; no se probó con cliente con línea |
| 2 | A4 F9 dice por qué | **Pasa** | F9 no abre el cobro y muestra «Corrige las cantidades marcadas antes de continuar.» Con cantidad 1, Cobrar se habilita |
| 3 | H7 diálogo | **Pasa** | Diálogo de cobro abierto en Pendientes, servidor detenido: «Sin servidor de sucursal: no se puede cobrar. Lo capturado se conserva.»; Cobrar deshabilitado; Enter no registra |
| 3 | H7 Pendientes | **Pasa** | Aviso sin servidor y «Cobrar» deshabilitado; al encender, se habilita solo |
| 3 | H7 Venta | **Pasa** | Con una pieza en el ticket y el servidor detenido: Cobrar deshabilitado, mismo aviso, F9 no abre el cobro; al encender, Cobrar vuelve |
| 4 | H1 | **Pasa** | Cobro de F1 (`S1V-000009`) con la respuesta perdida; al cerrar el diálogo la página dice «El cobro de S1V-000009 sigue sin resolverse. Resuélvelo aquí antes de cobrar otro documento.»; «Cobrar» de F2 (`S1V-000010`) deshabilitado. «Reintentar» da «El cobro de S1V-000009 quedó registrado. No se cobró de nuevo.» y F2 se libera |
| 4 | H1 opciones | Pasa con nota | Ofrece «Reintentar» y «Consultar»; «Cancelar» aparece solo cuando la consulta dice que no quedó registrado (así lo pide la prueba de IT-243). El guion del acta dice «repetir, consultar o cancelar» a la vez: ajustar el texto del guion, no el producto |
| 4 | H2 | **Pasa** | F2 cobrado, «Imprimir comprobante» dos veces: la primera sin marca (`copia=false`), la segunda con `*** COPIA ***` (`copia=true`) |
| 5 | H5 | **Pasa** | Devolución de un documento pagado con los pagos sin leer: «Registrar» deshabilitado y «No se pudieron leer los pagos; sin ellos no se puede reembolsar… Reintentar»; al reintentar aparece el renglón de reembolso |
| 5 | H6 | **Pasa** | Esc con la cantidad capturada pregunta («Salir y descartar») |
| 5 | H11 | **Pasa** | Arqueo con 10 contado: Esc pregunta antes de cerrar |
| 6 | H4 | **Pasa** | Movimientos que no se leen: «No se pudieron leer los movimientos… Reintentar», sin «no hay»; al reintentar, la lista vacía real |
| 6 | H3 | **Pasa** | Corte con la respuesta perdida (848.00 contado): la pantalla termina en «Turno cerrado. El corte quedó registrado», esperado 848.00, contado 848.00, diferencia 0.00 |

Sin errores 5xx, sin desbordes ni botones tapados. En la consola solo aparecen los `ERR_CONNECTION_REFUSED` del servidor detenido a propósito.

## Observaciones (no cambian el resultado; las decide el coordinador)

1. **A1 «En espera»:** con una cantidad inválida el botón se ve activo, aunque no guarda y dice por qué. Los demás botones se deshabilitan. Es una diferencia menor de presentación; puede ir en la iteración chica de D5.
2. **Hora mostrada:** el comprobante y la columna «Desde» marcan `2026-12-05 05:40` (UTC), aunque la sucursal es `America/Mexico_City` y eran las 23:40 del 4. El navegador de la demo estaba en UTC. Hay que confirmar si la pantalla usa la zona del navegador en lugar de la de la sucursal. Fuera del alcance de esta ola; conviene revisarlo antes de operar.
3. **H3:** no se distinguió si la pantalla volvió a enviar con la misma clave o si solo consultó el turno; el resultado visible es el que pide el acta: un solo corte y el detalle. La base se borró al terminar y no se contaron los cortes por SQL.

## Pendiente de ejecutar

- Cotización con cantidad inválida (A1), por permisos del usuario de la siembra.
- D1, D2, D4, D5 y D6 del acta siguen como estaban; esta demo solo cierra D3.

## Evidencia

Capturas claras y oscuras (`p1-foco` a `p6-corte`), el resultado `resultado-demo.json` y las bitácoras `corrida1.log` y `corrida2.log`, en `/tmp/claude-0/s/109328102040/scratchpad/demo-pos-2/` (temporal, fuera del repositorio; el coordinador decide si las conserva).
