# Cola «Taller encendido en todos los paquetes» (2026-12-28)

Orden de Ortega (2026-12-28): «A partir del siguiente instalador deja el taller encendido en cualquier paquete de instalación; si hay pantallas pendientes hay que terminarlas». `fis` no cambia (DEC-310), el PAC sigue solo en demo (DEC-295) y las citas (OC-21) quedan fuera. Auditoría de solo lectura sobre `main` `f25c3bd64`. Fichas IT-1120 a IT-1126; **IT-1127 a IT-1129 quedan libres**.

## Auditoría resumida

**(a) Pantallas y funciones de la E2 que faltan.** El taller está casi completo en `main`: las 20 acciones que manda el servidor (`ConsultarOrdenes.cs`) tienen pantalla (`orden-ficha.ts:64-88`); recepción, diagnóstico, presupuesto, autorización, surtido, devolución, reingreso, ejecución, mis trabajos (con incidencia y trabajo adicional), calidad, cierre, cobro complementario, crédito, entrega, garantías, tablero, expediente, técnicos y bahías, configuración e indicadores (IT-581, IT-803) ya están. IT-872 ya está resuelto en `main`. Faltan tres cosas de especificaciones aprobadas:
1. Editor de presupuesto: **búsqueda por vehículo con AUT y compatibilidad por línea** (SPEC-TAL-002 l. 176 y 243; el LEEME lo marca como «Pendiente»; `LineaDeOrden` no tiene `compatibilidad`). Ficha IT-1120.
2. Editor de presupuesto: **técnico y almacén por línea** (contrato de SPEC-TAL-002 §6.1; el LEEME lo marca como «Pendiente»; hoy solo se reenvían). Ficha IT-1121, con preguntas.
3. **Taller en tableta** (FR-TAL-048, DEC-300 D4): IT-781 nunca se lanzó; hay que volver a medir porque D3 (`cascaron.css:223`) ya quitó el mínimo de 960 px. Ficha IT-1122 (sustituye a IT-781).
Fuera por falta de datos o de decisión (no se fichan): indicadores 3 a 6 y 9 (P-36), tablero por rol, horas hábiles (P-30).

**(b) Pruebas que dependen del apagado.** `entorno.spec.ts:26-29`, `herramientas/banderas.prueba.mjs:103-111` y los recorridos (`banderas-recorrido.mjs` y su prueba, `preparar-web.mjs:41-42`). Las que fijan su propio entorno (`rutas.spec`, `cascaron.spec:204`, `anticipo-recibir.spec:159`, `panel-taller.spec`, `banderas-instalacion.spec`) no cambian. Todo esto entra en IT-1123.

**(c) Instaladores.** No hace falta ningún cambio funcional: la instalación normal no tiene `banderas.json`, así que valdrá lo compilado (`taller: true`). Restablecer a limpia quita el archivo y también queda encendido. La demo sigue escribiendo `taller:true,fis:true`. Faltan los comentarios, el LEEME y una guarda contra `"taller":false` (IT-1124), y el humo sobre el paquete (IT-1126). Para apagarlo en una instalación de prueba basta `banderas.json` con `{"banderas":{"taller":false}}`, que ya funciona (`banderas-instalacion.ts:28`).

**(d) Permisos, migraciones y semillas.** No falta nada:
- Los permisos `tal.*` y los roles semilla los declara `DeclaracionTaller.cs` en toda instalación.
- El módulo `tal` está habilitado por omisión (`Modulos.cs`, BR-CORE-008).
- Una licencia sin derechos de módulo no lo limita (`TopesDeLicencia.cs:162`).
- Los tipos de PC que admiten `tal` son caja, almacén, administración y taller; **mostrador no**: la prueba de IT-1123 lo cubre.

**(e) Riesgos.**
- Panel de Reportes (`lista-reportes.ts:98`): se apoya en la bandera y en el permiso; si el módulo está apagado, el servidor responde y el panel se oculta.
- Menú y tablero de inicio: ya se guardan con `modulo('tal')`.
- Los recorridos de las demás áreas verán Taller en el menú (`rediseno.mjs` ya lo contempla).
- En una instalación nueva, `tal.presupuesto_vigencia_dias` y `tal.concepto_mano_obra_libre` nacen vacíos: no se puede enviar un presupuesto ni capturar mano de obra libre hasta configurarlos en Administración → Parámetros. El 422 trae texto, pero el valor no se inventa (ver la pregunta 3).

## Tabla

| Ficha | Qué | Frente | Orden | Depende de | Estimación |
|---|---|---|---|---|---|
| IT-1120 | Presupuesto: búsqueda por vehículo y compatibilidad | VPS (pantallas) | 1 | — (lanzable ya) | M (medio día) |
| IT-1121 | Presupuesto: técnico y almacén por línea | VPS (pantallas) | 2 | IT-1120 fusionada; Q-1121-a/b | S-M |
| IT-1122 | Taller en tableta 768 y 1280×720 (sustituye a IT-781) | VPS (pantallas) | 3 | — (en paralelo con IT-1120 si solo toca CSS y el recorrido) | M |
| IT-1123 | **Encender Taller** (bandera compilada, pruebas, recorridos) | VPS (pantallas) | 4 | IT-1120, 1121 y 1122 fusionadas; DEC registrada | M |
| IT-1124 | Instaladores: comentarios, LEEME y guarda contra `"taller":false` | win-claude | 5 | programable ya; se fusiona tras IT-1123 (LEEME tras el PR 777) | S |
| IT-1125 | Documentos: SPEC-DEMO-001, guía de prueba, estado por módulo | VPS (Haiku) o coordinador | 6 | DEC registrada; junto con IT-1123 o después | S |
| IT-1126 | Humo tras instalar: web con Taller encendido, sin `banderas.json` | win-claude | 7 | IT-1123 y PR 786 fusionados | S-M |

Ni duet (orden de Ortega) ni OpenCode. Las reservas son disjuntas entre sí salvo en la cadena IT-1120 → IT-1121 → IT-1123 (`linea-formulario.ts`, `presupuesto*.ts`, `taller/LEEME.md`). Ningún PR abierto toca esos archivos al 2026-12-28, salvo el 777 (`instalador/LEEME.md`), el 786 (archivos de humo) y el 710 (`navegador/rediseno.mjs`, que no se reserva).

## Preguntas abiertas (para Ortega, vía coordinador)
1. **Q-1121-a:** ¿el asesor debe poder elegir técnico en el presupuesto? Hoy la lista de técnicos pide `tal.asignacion.administrar`, que el asesor no tiene. La recomendación es no: lo asigna el jefe.
2. **Q-1121-b:** ¿almacén por línea en la E2, o basta el parámetro `tal.almacen_surtido`? N8 recomienda usar el almacén de venta.
3. Configuración inicial del taller en una instalación nueva: ¿el instalador o el asistente inicial deben pedir la vigencia del presupuesto y el concepto de mano de obra libre? Hoy nacen vacíos por especificación. Si se quiere un aviso del tipo «falta para operar el taller», hace falta especificarlo; ninguna ficha lo programa.
4. DEC-300 D4: falta la medida exacta del mínimo de tableta y su token. No bloquea IT-1122.
