# Auditoría de las pantallas del POS contra el diseño y las especificaciones (IT-239, 2026-12-04)

Solo lectura de `main` en `0c87116d`; no se compiló ni se corrieron pruebas y **ningún escenario se reprodujo**: salen de
leer el código. Contraste: `04-architecture/diseno-interfaz.md`, SPEC-POS-001 y SPEC-VEN-001. Alcance: venta, cobro,
turno y devoluciones. No repite lo de `docs/aceptacion/` (de `AUDITORIA-pantallas-2026-12-04.md`, el movimiento de caja
sin respuesta, H1, y la reapertura, H6, ya tienen su arreglo en el código) ni lo que sigue abierto en el acta del POS.

Rutas relativas a `refaccionarias-platform/src/frontend/`; `ventas/` es `aplicacion/src/app/ventas/`.
«Programable» = se puede construir sin una decisión de negocio ni un cambio de especificación.

## Hallazgos en archivos libres

| # | Gravedad | Dónde | Escenario y defecto | Programable |
|---|---|---|---|---|
| H1 | Alta (dinero) | `ventas/pendientes.ts:246-285`, `ventas/cobro.ts:190` y `:351-356`, `ventas/cobro-dialogo.ts:323` | En Pendientes se cobra F1, se pierde la respuesta y se cierra el diálogo (se permite). La página no muestra aviso (no incluye `app-envio-sin-respuesta`) y deja pulsar «Cobrar» en F2. `nuevaVenta()` no hace nada con un envío sin respuesta: el diálogo titulado F2 muestra el estado de F1 y, al consultar con éxito, «Cobro registrado» con datos de F1. Quien cobra puede creer que F2 quedó pagado. Variante: si la consulta dijo «no quedó registrado» y se cierra sin cancelar el envío, `nuevaVenta()` pone la fase en captura pero el envío sigue congelado: «Cobrar» en el siguiente documento no hace nada y no dice por qué. El cambio en `cobro.ts` no es necesario si se resuelve en `pendientes.ts`. | Sí |
| H2 | Media (dinero) | `ventas/pendientes.ts:274` | «Imprimir comprobante» del diálogo de cobro manda siempre `copia=false`. Pulsado dos veces salen dos originales, sin marca ni bitácora. SPEC-POS-001 §5.1: `copia=false` solo la primera impresión. La venta de mostrador sí lo lleva (`venta-mostrador.ts:1579`). DEC-211 acepta repetir el original solo para el reembolso. | Sí |
| H3 | Media (turno) | `ventas/turno-dialogos.ts:607-692`, `ventas/turno-actual.ts:351-355`, `ventas/turnos.ts` (`cortarAjeno`) | Se pierde la respuesta del corte. Si se corrige un importe, sale el mismo `corteId` y llega «Ese corte ya estaba registrado. Actualiza la pantalla». Al cerrar el diálogo no se recarga (solo con resultado): sigue «Turno abierto» y el esperado y la diferencia no se muestran. Falta consultar el turno tras sin red, 5xx o `pos.corte.ya_registrado` (como ya hace la reapertura). | Sí |
| H4 | Media (mensaje engañoso) | `ventas/turno-actual.ts:269` y `:274-278`; `ventas/dialogos-venta.ts:339-343` | Un error de lectura se pinta como vacío: movimientos que fallan dicen «No hay movimientos en este turno»; cajas que fallan dicen «Todavía no hay cajas configuradas»; en ventas en espera salen a la vez el error y «No hay ventas en espera». Ninguno ofrece reintentar (diseño §4, estado vacío de error; NFR-USA-04). | Sí |
| H5 | Media (devolución) | `ventas/devolucion-panel.ts:561-575`, `:699-735` | Con reembolso, mientras `pagos-reembolsables` carga o si falla, `plan()` es nulo y «Registrar la devolución» queda habilitado: sale la devolución sin reembolso de caja. La protege el servidor (`ven.operacion.requiere_caja`), pero la pantalla no vuelve a leer los pagos y no hay reintento. La cancelación sí exige los pagos (`cancelacion-panel.ts:288`) y relee ante ese código. | Sí |
| H6 | Media (cierre accidental) | `ventas/documentos.ts:514`; `ventas/devolucion-panel.ts:595` y `ventas/cancelacion-panel.ts:293` | El panel del documento no tiene `guardia`: `Esc`, la X o un clic en el fondo lo cierran con cantidades capturadas sin preguntar, y también con la devolución o cancelación enviándose (se pierde en pantalla el folio y lo reembolsado). Cobro, movimiento y corte sí guardan el cierre. | Sí |
| H7 | Media (red caída) | `bibliotecas/nucleo/conexion/conexion.servicio.ts:70` | `puedeCobrar` no lo usa ninguna pantalla. Con «Sin servidor de sucursal» el cascarón dice «No se puede cobrar», pero «Cobrar», `F9`, Pendientes y el diálogo siguen habilitados. Diseño §8: ese estado bloquea el cobro. La parte de la venta de mostrador va con IT-236. | Sí |
| H8 | Media (espera) | `bibliotecas/nucleo/comun/llamar-api.ts:25` | Ninguna petición de caja o venta tiene tiempo de espera (solo `/core/salud`). Si el servidor acepta y no contesta, el cobro queda en «Cobrando…», el diálogo no se puede cerrar y nunca se llega a «No sabemos si quedó registrado», que es donde se puede consultar. El plazo es un valor técnico menor; debe tratarse como respuesta perdida. | Sí (el coordinador fija el plazo) |
| H9 | Baja (mensaje) | `ventas/comprobante.ts:51-83` | El comprobante de reembolso de una **venta** usa los textos de anticipo: «El anticipo ya está registrado», «No hay comprobante disponible para este anticipo», «reimprime desde Anticipos». | Sí |
| H10 | Baja (sin salida) | `ventas/catalogos-pos.ts:27-55` y `:72-86`; `ventas/declaracion.ts`; `ventas/cancelacion-panel.ts:309-320`; `ventas/documentos.ts:346` | Formas de pago y motivos de caja leídos con éxito (aunque vacíos) no se releen hasta recargar la aplicación: tras darlos de alta, la caja sigue diciendo que no hay. Arqueo y corte no ofrecen reintentar si las formas fallan; la cancelación tampoco si fallan los pagos; el detalle del documento no muestra carga ni reintento. | Sí |
| H11 | Baja (arqueo) | `ventas/turno-dialogos.ts:417-480` | El arqueo no guarda el cierre: `Esc` borra lo contado sin preguntar y permite cerrar a media petición. | Sí |
| H12 | Baja (permisos y teclado) | `ventas/turno-actual.ts:50` y formulario de apertura; `ventas/turnos.ts:170-173` | «Sin permiso» no ofrece siguiente acción (`irAlInicio` existe y no se usa); sin `pos.turno.abrir` «Abrir turno» queda deshabilitado sin explicar; si falla la lectura del turno propio, la lista ofrece cerrarlo como ajeno. | Sí |

## Anotado aparte: archivos en manos de IT-230 e IT-236

Números de línea de `main`. `venta-mostrador.ts` está reservado por IT-236 (con cambios sin confirmar al revisar): programar
después de integrarla. Ninguno de estos puntos aparece en las tareas de IT-230 o IT-236.

| # | Gravedad | Dónde | Escenario y defecto | Programable |
|---|---|---|---|---|
| A1 | Alta (dinero) | `ventas/venta-mostrador.ts:714-722` y `:1050-1068` | Se escribe una cantidad inválida (`2,5`, `0` o vacío). Se muestra el error, pero el ticket conserva la última cantidad válida (con `2,5`, quedó 2) y `cobrable` no mira `erroresDeCantidad`: `F9`, pendiente, crédito, cotización y espera usan una cantidad distinta de la que está en el campo. La devolución sí bloquea con errores. | Sí |
| A2 | Media (teclado y lector) | `ventas/venta-mostrador.ts:406`, `:837`, `:1088-1118`, `:1439`, `:1503`, `:1543` | Diseño §7: el foco vuelve a la búsqueda tras cada acción. No ocurre al entrar a la pantalla, al quitar una línea (el foco se pierde en el documento y lo leído con el escáner no llega a ningún campo), al elegir cliente o ajustar con botón (el Enter del lector vuelve a pulsar el botón), al resolver faltantes, al dejar pendiente ni al vender a crédito. | Sí |
| A3 | Media (red caída) | `ventas/venta-mostrador.ts` (botón y atajo de cobro, `:1397`) | Parte de H7 en la venta de mostrador. | Sí |
| A4 | Baja (mensaje) | `ventas/venta-mostrador.ts:930` y `:1397-1412` | Si falla la lectura del turno no se avisa; `F9` mientras se calcula o con el ticket vacío no hace nada ni dice por qué. | Sí |

## Revisado sin hallazgo

- **Atajos:** `F2`, `F3`, `F4`, `F8`, `F9`, `Alt+C`, `Alt+G` en la venta; con un diálogo abierto solo corren los de diálogo; la repetición de tecla no dispara; no se capturan teclas reservadas.
- **Cobro:** efectivo propuesto y seleccionado, Enter cobra, foco en «Nueva venta»; pago electrónico no genera cambio; sin diario no se cobra.
- **Respuesta perdida:** venta de mostrador, devolución y cancelación congelan el envío y ofrecen repetirlo o consultar.
- **Corte ciego:** el esperado se quita al leer un turno abierto y solo se pinta con la respuesta del cierre.
- **Rutas:** venta, ventas y caja piden bandera, tipo de PC y permiso por subsección.
- **No revisado:** anticipos, cotizaciones, saldo a favor, impresión en papel, medidas táctiles y de tableta en navegador, ni accesibilidad automática.
