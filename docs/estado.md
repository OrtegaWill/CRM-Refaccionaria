# Estado de la construcción

Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

> **Aviso de la auditoría del 2026-12-07:** el proyecto **no** está en pausa (lo estuvo el 2026-11-30). «Dónde estamos» y
> el inicio de «Iteraciones abiertas» son del 30-nov al 6-dic; las reservas más recientes están **al final** del archivo
> y las de IT-416 en adelante, en su ficha (en su rama). Reserva vigente = anotada aquí o en la ficha **y** con la rama sin
> integrar (`docs/README.md` §4). Estado actual: última entrada de `docs/CHECKPOINT.md`; por módulo: `docs/estado-por-modulo.md`.

## Foto del 8 de diciembre de 2026 (coordinador)

Las reservas de IT-416 en adelante viven en su ficha (`docs/iteraciones/IT-nnn.md`); aquí solo el estado. Detalle y siguiente paso: última entrada de `docs/CHECKPOINT.md`.

- **Fusionadas (PR 263 a 289):** CRM CR1 a CR4 y CR4b (IT-417, IT-437, IT-441), TER por llave (IT-440), SYN-04 (IT-430), fiscal FX6b (IT-433), instalador de demostración fase A (IT-445), generador de la demo D1 (IT-443), tope de `contadores` a 40 min (IT-447), demo D0 (IT-442).
- **En CI:** PR 290 (D2 historial, IT-444), PR 291 (fase B preparador, IT-445b), PR 292 (la CI corre `herramientas-demo`, IT-449).
- **En cola:** D4 validación integral (IT-446, tras 290 y 291). Sin lanzar: SYN-05 (espera V1A-K1), V1-d, V2 y T1 (especificación en borrador).
- **Autorización de equipos:** en pausa por orden de Ortega; análisis en `docs/propuestas/analisis-autorizacion-dispositivos-v2-2026-12-08.md`.

Prototipo de interfaz del POS y Design System (`Prototipo/`) aprobados como línea de diseño de toda la plataforma (DEC-065). Design System normativo en el expediente: `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` (SC-003).

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos), todas el 2026-11-30: **IT-001** (DEC-064, pull request 1), **IT-003** (DEC-069, pull request 2: Entity Framework Core 10) e **IT-004** (DEC-072, pull request 4: primeras tablas `core_organizacion`, `core_empresa`, `core_sucursal`) aceptadas e integradas. El servidor de sucursal arranca, responde su salud y queda vigilado por pruebas de arquitectura, migraciones repetibles e integración continua. Todavía no hay ninguna historia de usuario construida.

## Iteraciones abiertas y reservas vigentes

**IT-388 (OC-06):** `Modulos/Taller/**`, pruebas de Taller, `migrations/tal/`, solución, anfitrión, pruebas de arquitectura y de SYN que listan módulos, migraciones de `core/` y `syn/`, `permisos.md`, `catalogo-api.md`, `catalogo-tablas.md`, `modelo-fisico.md`. **IT-389 (OC-22):** `app/taller/**`, `bibliotecas/nucleo/taller/**`, rutas, entornos, menú, banderas. **IT-390 (OC-33):** `Conceptos.cs`, pruebas de Catálogo, `app/catalogo/{concepto-formulario,conceptos,cambio-masivo}.ts`, SPEC-CAT-001. **IT-391 (documentos):** SC-029, especificaciones del taller, fila TAL del diccionario.
















**IT-359 (H-03 B):** reserva `app/credito/abono-formulario.{ts,spec.ts}`, su LEEME y SPEC-FIN-001. **IT-343 e IT-344 lanzadas** con las reservas de sus fichas, sobre `main`.

**IT-358 (pantallas H-46, H-39, mensaje H-45):** reserva `conteo-detalle`, `inventarios.mensajes.ts`, `administracion/usuarios/`, `nucleo/administracion/` y mensajes de abonos.

**IT-357 (H-39 y DEC-220, servidor):** reserva `Modulos/Core/`, sus pruebas, SPEC-CORE-001 y 002, criterios y casos de prueba.

**IT-356 (H-46 servidor, DEC-230):** reserva `Conteos.cs`, `ErroresInventarios.cs`, pruebas de conteos, SPEC-INV-002 y sus documentos derivados salvo `catalogo-api.md`.

**Fila de integración (DEC-229):** un programador tiene las ramas revisadas sin integrar, sus worktrees y las tandas; no toca IT-355.

**IT-355 (H-45, sobre IT-353):** reserva `Modulos/Finanzas/`, sus pruebas y SPEC-FIN-001; ampliada (DEC-228) a `Ventas.Aplicacion/DevolverVenta.cs` y sus pruebas, `database/migrations/fin/0006_*`, `Pruebas/Arquitectura/Cuentas/CuentasDeFinanzas.cs`, las pruebas que cuentan migraciones, `catalogo-api.md`, SPEC-VEN-003 y `ModulosDeNegocioPruebas.cs` (una línea, bajo DEC-227).

**Ola 1 (DEC-225):** IT-353 reanudada; reserva ampliada a `Pruebas/Integracion/Finanzas/CreditoPruebas.cs`, SPEC-FIN-001 y SPEC-VEN-001 (solo la precisión de H-48 A).

**IT-354 (prueba de usuarios y grupo «modulos», sobre IT-339):** reserva `administracion/usuarios/` y `.github/workflows/backend.yml`.

**IT-353 (autorización de crédito ligada al cliente):** reserva `Finanzas.Aplicacion/Credito.cs`, `Ventas.Aplicacion/ConfirmarVenta.cs` y sus pruebas.

**IT-352 (devolución a proveedor, sobre IT-330):** reserva `compras/{devolucion-formulario,compra-detalle}.ts` y sus spec.

**IT-350 (devolución en pantalla, sobre IT-348):** reserva `ventas/devolucion-panel.ts`, `bibliotecas/nucleo/ventas/devoluciones.mensajes.ts` y sus spec.

**IT-351 (mostrador, sobre IT-328 e IT-325):** reserva `ventas/{venta-mostrador,carrito}.ts` y sus spec.

**IT-349 (devolución, almacén contra destino):** reserva `Ventas.Aplicacion/DevolverVenta.cs` y sus pruebas.

**IT-342 (convertir cotización, una sola lista):** reserva `Ventas.Aplicacion/CalcularPrecios.cs` y sus pruebas.

**IT-348 (corte y avisos del POS, sobre IT-340):** reserva `ventas/{turno-dialogos,declaracion,cobro-dialogo,devolucion-panel,anticipo-detalle}.ts` y sus spec, `ventas/{turno-actual,cierre-ajeno}.spec.ts` y `herramientas/recorrido/navegador/{venta,devoluciones,anticipos,tienda}.mjs`.

**IT-347 (sesión y dueño de envíos pendientes):** reserva `sesion.servicio.ts`, `sesion.interceptor.ts`, `comun/diario-de-envios.ts` y sus spec.

**IT-346 (cierre de sesión con envío congelado, sobre IT-331):** reserva `app/catalogo/cambio-masivo.ts`, `CapturaServicio`, `app/confirmar-cierre/` y sus spec.

**IT-345 (mensajes de error):** reserva los `*.mensajes.ts` y `administracion.errores.ts` que nombra el hallazgo y sus spec.

**IT-341 (reanudar versión incompleta, sobre IT-336):** reserva `Versiones.cs`, `CargaEnSegundoPlano.cs`, `ProcesadorDeVersiones.cs`, la prueba de IT-336 y migraciones de `aut`.

**IT-339 (listas de usuarios y PCs, sobre IT-335):** reserva `usuarios.ts`, `pcs.ts` y sus spec.

**IT-340 (releer tras corte, reversa y abono, sobre IT-320):** reserva `app/ventas/turno*`, `app/credito/{abonos,reversa-abono,abono-formulario}.ts` y sus spec.

**IT-338 (409 reintentable ante interbloqueo):** reserva `ManejoErroresMiddleware.cs`, un archivo nuevo de pruebas de integración y la sección de errores de `catalogo-api.md`.

**IT-337 (una sola pestaña toma la operación abandonada):** reserva `bibliotecas/nucleo/comun/operacion-con-diario.ts` y su spec.

**IT-336 (prueba literal de AC-AUT-04):** solo el archivo nuevo `CriteriosLiteralesE1AutomotrizPruebas.cs` y su ficha.

**IT-335 (diálogos de CRM, línea de crédito y administración):** reserva `app/crm/{panel-registro,panel-nueva-tarea}.ts`, `app/credito/linea-*`, formularios de usuario, PC y rol de `app/administracion/` y sus spec.

**IT-334 (búsqueda de catálogo y ciclo de sustitutos, sobre IT-302 e IT-303):** reserva `Conceptos.cs`, `Contratos.cs` de CAT, `BusquedaDePartes.cs`, migraciones de `cat` y sus pruebas.

**IT-332 (sonda con autorización pendiente):** reserva `bibliotecas/nucleo/autorizacion/autorizacion.interceptor.ts` y `app/autorizacion/interceptor.spec.ts`.

**IT-330 (teclado en inventario y compras, sobre IT-324):** reserva `app/inventarios/{ajuste-formulario,movimiento-formulario,traspaso-detalle,traspaso-formulario}.ts`, `app/compras/{compra-detalle,compra-formulario}.ts` y sus spec.

**IT-331 (diálogos en precios y terceros):** reserva `app/catalogo/{cambio-masivo,precios}.ts`, `app/terceros/{contacto-formulario,direccion-formulario}.ts` y sus spec.

**IT-329 (recuperación del cobro sin espera):** reserva `bibliotecas/nucleo/pos/diario-de-cobro.ts`, `app/ventas/cobro.ts` y sus spec.

**IT-328 (teclado y diálogos del mostrador):** reserva `app/ventas/venta-mostrador.ts`, `dialogos-venta.ts`, `saldo-favor-dialogo.ts`, `app/autorizacion/dialogo-autorizacion.ts` y sus spec.

**IT-327 (pruebas literales de E1, segunda parte):** solo archivos nuevos `CriteriosLiteralesE1*.cs` en las pruebas de integración de Ventas (volumen), Compras, Terceros y Sincronización, y su ficha.

**IT-324 (inventario en pantalla, sobre IT-312):** `conteo-detalle.ts`, ajuste y traspaso de `app/inventario/` y sus spec.

**IT-325 (texto de cotizaciones, sobre IT-313):** `cotizaciones.mensajes.ts` y su spec.

**IT-326 (indicadores de CRM, sobre IT-319):** `app/crm/indicadores.ts` y su spec.

**IT-322 (pruebas literales de E1, 2026-12-05):** reserva `Pruebas/Integracion/Ventas/CriteriosLiteralesE1Pruebas.cs` (nuevo) y su ficha.

**2026-12-05:** IT-321 (`app/catalogo/importacion.*`; sobre IT-315).

**2026-12-05:** IT-320 (`app/credito/` abono y abonos).

**2026-12-05:** IT-319 (`app/cascaron/`, `crm/mis-pendientes`, `automotriz/ficha-parte`), IT-305 en curso sobre IT-316.

**2026-12-05:** en cola IT-318 (CRM e índices, tras IT-310).

**2026-12-05:** IT-317 (`volumen.yml`); IT-308 en curso.

**2026-12-05:** IT-316 (`herramientas/recorrido/`, `recorridos.yml`; IT-305 espera a que cierre).

**2026-12-05:** en cola IT-315 (`app/catalogo/`, `app/terceros/`).

**2026-12-05:** IT-314 (especificaciones de CAT, TER, CRM y REP).

**2026-12-05:** IT-313 (`venta-mostrador.ts`, `credito/estado-cuenta.ts`; sobre IT-294).

**2026-12-05:** IT-312 (`app/inventarios/`).

**2026-12-05:** IT-311 (matriz de trazabilidad).

**2026-12-05:** en cola IT-308 (pantallas REP), IT-309 (REP servidor), IT-310 (CRM).

**2026-12-05:** IT-306 (flujos nuevos `recorridos.yml` y `volumen.yml`), IT-307 (SPEC-VEN-001 a 003). En cola: IT-302 (CAT), IT-303 (AUT), IT-305 (recorridos).

**2026-12-05:** IT-304 (módulo INV servidor).

**2026-12-05:** IT-301 (documentos de TAL del expediente).

**2026-12-05:** IT-300 (`instalador/`).

**2026-12-05:** IT-298 (módulo COM servidor), IT-299 (`app/compras/` salvo `compra-formulario.*`).

**2026-12-05:** IT-296 (`ventas/dialogos-venta.ts`, `ventas/turno-dialogos.ts`), IT-297 (`compras/compra-formulario.ts`).

**2026-12-05, 04:50:** IT-292 (CORE archivos), IT-293 (FIN saldos iniciales y migración fin), IT-294 (`venta-mostrador`, `finanzas.tipos.ts`, `app/credito/`), IT-295 (matriz y LEEME del instalador).

**2026-12-05, 04:40:** IT-291 (`app/ventas/regla-formulario.ts` y su spec).

**2026-12-05, 03:30:** IT-290 (`app/credito/` reversa y abonos; `app/ventas/envio-sin-respuesta.ts` si hace falta).

**2026-12-05, 02:45:** IT-289 (matriz de trazabilidad y SPEC-VEN-003).

**2026-12-05, 02:00:** IT-287 (N-11: Core contratos y archivos, Catálogo y Terceros según el plan; sobre IT-286 e IT-268). IT-288 (migración `fin/0004`, `SaldosIniciales.cs` y sus pruebas, SPEC-FIN-001).

**2026-12-05, 01:40:** IT-285 (`nucleo/finanzas/finanzas.servicio.ts`, `app/credito/`, `Reembolsos.cs` y su prueba, SPEC-FIN-001; sobre IT-283). IT-286 (prueba nueva en `Pruebas/Integracion/Fiscal/` y la tarea de revisión de notas en Fiscal; sobre IT-261).

**2026-12-05, 01:25:** IT-284 (`app/ventas/venta-mostrador.ts`, `cobro.ts` y specs).

**2026-12-05, 00:25:** IT-283 (Caja, contrato de FIN para reversa de abono, `app/credito/abonos.ts` y `reversa-abono.ts`; sobre IT-281 con IT-273 por integrar).

**2026-12-05, 00:15:** IT-282 (`app/ventas/cotizacion-flujo.ts`, `app/inventarios/kardex.ts` y specs).

**2026-12-04, 11:58 p.m.:** IT-281 (`SaldosIniciales.cs` y sus pruebas, SPEC-FIN-001, `nucleo/finanzas/finanzas.tipos.ts`; sobre IT-260).

**2026-12-04, 11:55 p.m.:** IT-280 (`credito/estado-cuenta.ts`, `ventas/regla-formulario.ts` y `reglas.ts`, `reportes/formato.ts` y specs).

**2026-12-04, 11:48 p.m.:** IT-279 (Compras backend y pruebas, pruebas de Reportes, SPEC-COM-001; sobre IT-277).

**2026-12-04, 11:47 p.m.:** IT-278 (`app/ventas/impresion.ts` y specs de comprobantes). IT-273 amplía a `app/credito/abonos.spec.ts`.

**2026-12-04, 11:35 p.m. (reactivación, DEC-215):** IT-273 (`app/credito/` abono, reversa y adaptador; sobre IT-267), IT-274 (matriz y SC-026; sobre IT-235), IT-275 (`docs/guia-prueba-pos.md`), IT-276 (`docs/huecos-pos-2026-12-03.md`), IT-277 (REP cartera y `ConsultasCarteraParaReportes.cs`; sobre IT-271). Demo del POS: aprobador, solo `docs/aceptacion/OLA-POS-2-demo-2026-12-04.md`. Reservas en cada ficha.

**2026-12-04, 10:47 p.m.:** IT-272 (`PropiedadDelLibroPruebas.cs`), corrección de CI.

**2026-12-04, 10:31 p.m.:** IT-271 ampliada a `Modulos/Compras` y `nucleo/compras` (aviso de dañados y C2-c parte COM).

**2026-12-04, 10:16 p.m.:** IT-271 (`app/compras`; sobre IT-259).

**2026-12-04, 10:03 p.m. (DEC-214):** IT-267 (H8: `nucleo/comun`, `pos`, `ventas`, `app/ventas`, `app/caja`, SPEC-POS-001), IT-268 (N-04: `Anfitrion.Sucursal`, `Core` respaldo, `cascaron`, `nucleo/control`), IT-269 (SC-026, documentos), IT-270 (`instalador/`, sobre IT-255). Pendiente del coordinador: SPEC-CORE-002 §5.1 (sonda y campo `certificado`) cuando IT-261 entregue.

**2026-12-04, 9:55 p.m. (máximo paralelismo hasta las 10:44):** además IT-262 (rutas de `Inventarios`), IT-263 (`nucleo/finanzas` y `app/credito`, SPEC-FIN-001), IT-264 (`docs/borradores/taller-ola0-*`), IT-265 (SPEC-TER-001, matriz) e IT-266 (aprobación POS).

**2026-12-04, 9:45 p.m.:** en curso IT-257 (AUT), IT-259 (`Modulos/Compras`; sobre IT-256), IT-260 (C2-b: Caja, Finanzas, Crm; sobre IT-252 e IT-231) e IT-261 (C2-d: Fiscal, Terceros, Catalogo, SPEC-CORE-002; sobre IT-252).

**2026-12-04, 9:55 p.m.:** IT-231 revisada (PASA doble), en fila tras IT-225. En cola, menores de IT-231: prueba del cuerpo del 428 de la reversa; `documentoVentaId` admite nulo en `finanzas.tipos.ts` (revisar pantallas de cartera y abono antes de usar saldos iniciales); §14 aún dice «Propuesta»; SPEC-FIN-001 §5.1 «una vez por llamada» en `aplicacion.registrada`; REP sin saldo de saldos iniciales.

**2026-12-04, 9:35 p.m. (DEC-213):** IT-257 (`Modulos/Automotriz`, `aut/`, SPEC-AUT-001; sobre IT-248); IT-258 (`Modulos/Inventarios`, SPEC-INV-001; sobre IT-247); IT-259 en cola (`Modulos/Compras`; sobre IT-256).

**2026-12-04, 9:20 p.m.:** IT-255 (`instalador/`; sobre IT-245); IT-256 (`Modulos/Reportes` y `Modulos/Compras`; sobre IT-241). Requieren decisión (próxima hoja): AU-2, RC-1, FI-5 de IT-254 y el negativo pendiente al desactivar almacén (revisión 2 de IT-247).

**2026-12-04, 9:10 p.m.:** IT-251, solo una prueba nueva en `Pruebas/Integracion/Transversales/`.

**2026-12-04, 9:05 p.m.:** IT-252 (C2-a: canal, arranque, `AccesoPorRuta`, rutas de VEN, SPEC-CORE-002; sobre IT-248, IT-247 e IT-212); IT-253 (pruebas de volumen de VEN y TER); IT-254, auditoría de lo que quedó sin revisar, solo lectura.

**2026-12-04, 9:00 p.m.:** IT-244 se cierra sin integrar (H8, el plazo de 30 s, no pasó tres revisiones). IT-250 lleva H3-H6 y H9-H12 (sobre IT-243). IT-251 (H8 y el cobro repetido por documento) empieza por diseño: `docs/borradores/diseno-h8-plazo.md`.

**2026-12-04, noche (DEC-212):** IT-246 (`Modulos/Sincronizacion`, `syn/`); IT-247 (`Modulos/Inventarios`, SPEC-INV-002; sobre IT-224); IT-248 (`Modulos/Catalogo` declaración, SPEC-CAT-001; sobre IT-233); IT-249, documentos. En cola: IT-245 (`instalador/`, sobre IT-242). C2 y N-11 según el plan de IT-249.

**2026-12-04, 7:22 p.m.:** IT-241 (`Modulos/Compras`) e IT-242 (`instalador/`).

**2026-12-04, 7:20 p.m.:** IT-237 a IT-240 en main. IT-243 (`ventas/pendientes`, `cobro*`, `venta-mostrador`, `LEEME`) e IT-244 (turno, devolución, cancelación, documentos, comprobante, catálogos del POS y `llamar-api`), ambas sobre IT-236. Números IT-241 e IT-242 reservados para compras e instalador (cuando haya margen).

**2026-12-04, 7:10 p.m., documentos:** IT-237 (hoja de decisiones), IT-238 (auditoría de cobertura), IT-239 (auditoría de pantallas del POS), IT-240 (plan del taller). Cada una, un archivo nuevo.

**2026-12-04, 7:05 p.m.:** IT-233 entregada (H4 ya estaba resuelto). IT-235 (pruebas de VEN; sobre IT-224); IT-236 (`app/ventas/`; sobre IT-230).

**2026-12-04, 7:00 p.m.:** integrados PR 134 y 135. IT-231 (`fin/0003` y `Modulos/Finanzas`; sobre IT-224); IT-232 (`Modulos/Caja` y sus pruebas); IT-233 (`Modulos/Core` y `Modulos/Catalogo`, SPEC-CORE-002; sobre IT-227); IT-234, documentos.

**2026-12-04, 6:05 p.m.:** IT-230, menores del POS (sobre IT-209, IT-208 e IT-228): `ventas/cobro.ts`, `venta-mostrador.ts`, `automotriz/`, `inventarios/captura-sesion.ts`, `nucleo/captura/` y la prueba de rol de reembolso.

**2026-12-04, 6:05 p.m.:** IT-200 e IT-203 integradas (PR 131). IT-229, documentos (`permisos.md`, SPEC-CRM-001, SPEC-TER-001, SPEC-FIN-001, SC-024, SC-025).

**2026-12-04 (DEC-211):** al integrar IT-215, después del PR 131, aclarar en `permisos.md` que la «L» del Gerente en `cat.precio.administrar` no incluye cambiar el margen mínimo (solo Administrador de empresa).

**2026-12-04, 5:45 p.m.:** IT-216 e IT-213 integradas (PR 128 y 130). IT-227 (H6 en TER, CAT y AUT; sobre IT-200 e IT-215); IT-228 (ruta de importación en `app/ter-cat/` y `app/terceros/`; sobre IT-200).

**2026-12-04, 5:40 p.m.:** IT-210 integrada (PR 129). IT-226 (`instalador/linux/confiar-pc.sh`, sus pruebas e `instalador/LEEME.md`).

**2026-12-04, 5:40 p.m.:** IT-224 (INV, FIN y cancelar/devolver de VEN; parte de IT-211); IT-225 (pantallas `app/credito/` de saldos iniciales). POS de CM-1 y menores del POS esperan a IT-209.

**2026-12-04, 5:35 p.m., documentos:** IT-223 (diccionario, catálogo de tablas, SPEC-CORE-002, casos de uso y épicas del taller, SRS, requisitos de giro, matriz, SC-024 y SC-025).

**2026-12-04, 4:55 p.m. (DEC-210), documentos:** IT-218 (un borrador); IT-219 (anexos de SC-025); IT-220 (matriz y acta del POS); IT-221 (guía por rol y notas de versión); IT-222 (un borrador). En cola por carga del servidor: saldos iniciales en pantalla (FIN-SI-2), menores del POS de IT-191 y IT-192.

**2026-12-04, 4:45 p.m. (DEC-209):** IT-214 (`Modulos/Fiscal`, sus pruebas y pantallas, SPEC-FIS-001); IT-215 (margen mínimo en CAT, SPEC-CAT-001); IT-216 (`HistorialDeSeguimiento.cs`, pruebas de CRM, SPEC-CRM-001 y FIN-001); IT-217 (documentos de taller, alcance, historias). En cola: R5 y R6 (tras IT-210).

**2026-12-04, 4:40 p.m. («lanza las 6 tareas»):** IT-208 (cotización y búsqueda automotriz, pantalla; sobre IT-192); IT-209 (marca de copia; sobre IT-192; Caja y reembolsos en pantalla); IT-210 (`instalador/`, `instalador.yml`, SPEC-INS-001); IT-211 (`Modulos/Finanzas` y sus pruebas); IT-212 (`CanalDePeticionesMiddleware.cs`, pruebas de Sincronización); IT-213 (`app/administracion/parametros/`).

**2026-12-04, 4:05 p.m.:** integradas IT-183 (PR 122) e IT-191 (PR 120); sus reservas quedan libres.

**2026-12-04, documentos:** IT-207 (SPEC-FIS-002 y `docs/borradores/cfdi-express-respuestas.md`).

**2026-12-04 (DEC-208), documentos de taller:** IT-205 (`00-governance/cambios/`, `catalogo-api.md`, `catalogo-tablas.md`, modelo físico de TAL); IT-206 (archivos nuevos en `08-specifications/taller/` y un borrador).

**2026-12-04, 3:45 p.m. (DEC-207):** IT-200 (`Modulos/Terceros`, sus pruebas y migraciones; contratos nuevos de lista y moneda; `permisos.md`); IT-201 (`ven/0013`, cotizaciones); IT-202 (`Modulos/Core` salvo `CoreModulo.cs`, `Modulos/Inventarios`, sus pruebas y migraciones, SPEC-CORE-002); IT-203 (`app/terceros`, `nucleo/terceros`); IT-204 (`Modulos/Reportes`). En cola: marca de copia y vehículo en pantalla (tras IT-192), D-23 (tras IT-196), saldos iniciales (tras IT-200), CM-1, SY-3, FI-1 a FI-3 (tras IT-183 e IT-195), IN-3.

**2026-12-04, 3:32 p.m. (DEC-206):** IT-193 e IT-194 integradas. IT-196 (`probar-windows.ps1`, `liberacion.yml`, `instalador.yml`); IT-197, IT-198 e IT-199 (un documento nuevo cada una, solo lectura).

**2026-12-04, 3:30 p.m. (DEC-206):** IT-193 (seguimiento de auditorías, archivo nuevo); IT-194 (SPEC-FIS-001 y `catalogo-tablas.md`); IT-195 (`Pruebas/Integracion/Finanzas/`). IT-192 reúne IT-182, 184, 185 y 192 (reserva ampliada a sus `.spec.ts`); el PR 119 no se fusiona.

**2026-12-04, 3:20 p.m.:** el PR 114 no se fusiona (L62); IT-182 se corrige en `/root/wt/IT-185` con reserva ampliada a `app/inventarios/ajuste-formulario*`, `traspaso-formulario*` y `bibliotecas/nucleo/inventarios/`.

**2026-12-04, 3:10 p.m. (DEC-206):** IT-187 (`liberacion.yml` y lista 11.5); IT-188 (`catalogo-api.md`, SPEC-COM-001, SPEC-CORE-002); IT-189 (guías por rol y de POS, notas de versión); IT-190 (matriz de trazabilidad y fichas de módulo pos, ventas, inventarios, finanzas, terceros); IT-191 (`Pruebas/Integracion/Caja/` y un archivo nuevo en `Ventas/`); IT-192 (sobre IT-185: `app/ventas/cobro.ts`, `pendientes*`, `anticipos*`, `app/credito/abono-formulario*`, `reversa-abono*`; IT-185 ya entregada).

**2026-12-04 (DEC-206):** IT-167 (PR 113), IT-168 (PR 111), IT-171 (PR 112), IT-174 (PR 115), IT-172 e IT-173 (PR 116), IT-186 (PR 117) e IT-187 (PR 118) integradas; IT-188 a IT-190 en main. IT-175 a IT-179 integradas (documentos). En curso: IT-180 (D-13; `/root/wt/IT-180`: SPEC-VEN-002 y SPEC-AUT-001), IT-181 (fichas de la cola; `/root/wt/IT-181`: borrador nuevo) IT-182 (programador-2, `/root/wt/IT-182`: `bibliotecas/nucleo/comun/envio-congelado*` y `operacion-con-diario*`) e IT-183 (programador-1, `/root/wt/IT-183`: la reserva de su ficha, `Modulos/Fiscal` y pantallas de `fiscal` salvo `estado-fiscal*`). IT-180 e IT-181 integradas. IT-184 (programador-2, `/root/wt/IT-184`, sobre IT-182: `app/ventas/cobro*` y su LEEME). IT-185 (programador-2, `/root/wt/IT-185`, sobre IT-184: `app/credito/abono-formulario*`, `reversa-abono*`, `app/ventas/pendientes*`, `anticipos*`). IT-186 (programador-1, `/root/wt/IT-186`: `instalador/pruebas/probar-respaldo-*`).

**2026-12-04, 1:10 p.m. (DEC-200, solo POS):** reservas vigentes: IT-166 e IT-169 integradas (PR 110); documentos de POS integrados a `main` (`bb3dda2e`), reserva liberada; IT-170 integrada. IT-171 (programador-1, `/root/wt/IT-171`: `DeclaracionVentas.cs`, prueba nueva en `Pruebas/Integracion/Ventas`, `entorno.ts` y su spec, `banderas.prueba.mjs`, `LEEME-anticipos.md`, SPEC-VEN-003, `permisos.md`). IT-172 (medida, sin subir); IT-173 (programador-1, `/root/wt/IT-173`, sobre IT-172: `HistorialDeDocumentos.cs`, `database/migrations/ven/`, pruebas del historial y de migraciones). IT-167 (programador-1, `/root/wt/IT-167`: `Modulos/Inventarios/`, prueba nueva en `Pruebas/Integracion/Inventarios`, `catalogo-api.md`, especificaciones de inventarios); IT-168 (PR 111: `instalador/` y `.github/workflows/instalador.yml`); IT-174 (167b; programador-2, `/root/wt/IT-174`: formularios y listas de ajustes y traspasos, `bibliotecas/nucleo/inventarios/`). Las tablas y notas de abajo son anteriores y están cerradas.

**2026-12-03, sesión retomada:** en curso IT-057, IT-062 e IT-064, y la revisión (ciclo 2) de IT-060 e IT-061. Las reservas siguen vigentes; qué falta en cada una está en `docs/CHECKPOINT.md`, «Relevo de sesión».

**Pausa levantada (DEC-098).** Aceptación por tanda y aprobador según el riesgo. Un programador solo toca archivos de una reserva vigente a su nombre. **Delegación vigente (DEC-071 y DEC-076):** los planes técnicos que genera el coordinador quedan aprobados y se lanzan sin pedir aprobación; lo técnico menor lo decide el coordinador y lo informa (A); una recomendación de negocio sin respuesta en el siguiente mensaje se adopta por omisión, marcada y revisable, salvo dinero, datos reales, lo fiscal o lo que ve el cliente (B); aceptaciones y preguntas van agrupadas por tanda (D). La aceptación final de cada iteración sigue siendo de Ortega, con respuesta expresa.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|

## Iteraciones cerradas

| Iteración | Programador | Resultado | Cierre |
|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor | programador-1 | Aceptada; 12 criterios verificados; 21 pendientes registrados en su ficha | 2026-11-30 |
| IT-003 Cambio del ORM a Entity Framework Core 10 | programador-1 | Aceptada (DEC-069); 11 criterios verificados; EF Core 10.0.15 y Microting 10.0.14; pull request 2 | 2026-11-30 |
| IT-004 Primeras tablas: organización, empresa y sucursal | programador-1 | Aceptada (DEC-072); 13 criterios; `core/0001`; transacción compartida; rutas declaradas una vez; pull request 4 | 2026-11-30 |
| IT-002 Estructura de la aplicación web y base del Design System | programador-2 | Aceptada (DEC-074); 13 criterios; SC-005 opción B; pull request 3 | 2026-11-30 |
| IT-007 Mantenimiento de la integración continua del servidor | programador-2 | Aceptada (DEC-077); pendientes 13–15 de IT-001 resueltos; pull request 6 | 2026-11-30 |
| IT-006 Componentes de interfaz | programador-2 | Aceptada (DEC-078); búsqueda, tabla, panel, diálogo; SC-006; pull request 5 | 2026-11-30 |
| IT-008 Prueba intermitente del registro de acceso | programador-2 | Aceptada (DEC-078); pull request 8 | 2026-11-30 |
| IT-009 Mantenimiento de la integración continua (segunda parte) | programador-2 | Aceptada (DEC-082); gitleaks por rango, digest, acciones por SHA, auditoría npm; pull request 9 | 2026-11-30 |
| IT-005 Usuarios y sesión | programador-1 | Aceptada (DEC-083); tras rechazo, 2.ª revisión y aprobador; pull request 7 | 2026-11-30 |
| IT-010 Componentes de interfaz (segunda parte) | programador-2 | Aceptada (DEC-084); selector, segmentado, pestañas, contador, notificación; pull request 10 | 2026-11-30 |
| IT-012 Cascarón de la aplicación web | programador-2 | Aceptada (DEC-089); sesión en memoria, atajos, conexión, inactividad, paleta, SC-007; pull request 11 | 2026-11-30 |
| IT-013 Cascarón, segunda parte (reautenticación) | programador-2 | Aceptada (DEC-090); estado de reautenticación, confirmación del cierre y pantalla de cambio de contraseña; pull request 12 | 2026-11-30 |
| IT-011 Canal de peticiones, permisos y administración de CORE | programador-1 | Integrada sin esperar a Ortega (DEC-098 F); su aceptación va en bloque con SPEC-CORE-001; pull request 13 | 2026-11-30 |
| IT-014 Cascarón, tercera parte | programador-2 | Integrada (DEC-098 F); terminal revocada, menú por permisos, cambio de contraseña, sin inactividad; pull request 14 | 2026-11-30 |
| IT-016 Administración de CORE en la interfaz | programador-2 | Integrada (DEC-098 F); usuarios, roles, sucursales y empresa; banderas de IT-015 apagadas; pull request 15 | 2026-11-30 |
| IT-017 SYN-001a en la interfaz (PC con par de claves) | programador-2 | Integrada (DEC-098 F); detrás de `pcConParDeClaves` apagada; pull request 17 | 2026-12-01 |
| IT-015 Política de acceso completa (servidor) | programador-1 | Integrada (pull request 16) | 2026-12-01 |
| IT-019 Windows en CI y banderas de IT-015 | programador-2 | Integrada (pull request 18) | 2026-12-01 |
| IT-020 SPEC-CORE-002 en la interfaz | programador-2 | Integrada (pull request 19); detrás de la bandera `core002` | 2026-12-01 |
| IT-018 SYN-001a en el servidor | programador-1 | Integrada (pull request 20); el servidor arranca en producción con PCs reales | 2026-12-01 |
| IT-021 SPEC-CORE-002 en el servidor y bandeja de salida | programador-1 | Integrada (pull request 23) | 2026-12-01 |
| IT-022 Instalador del servidor de sucursal | programador-2 | Integrada (pull request 22); Linux y Windows | 2026-12-01 |
| IT-023 TER-001 y CAT-001 en el servidor | programador-1 | Integrada (pull request 25), tras 2 ciclos de revisión | 2026-12-02 |
| IT-024 TER-001 y CAT-001 en la interfaz | programador-2 | Integrada (pull request 24), tras 2 ciclos de revisión; `terCat` encendida | 2026-12-02 |
| IT-025 Respaldo programado y restauración | programador-2 | Integrada (pull request 26), tras 2 ciclos de revisión | 2026-12-02 |
| IT-026 Restricción por tipo de PC y pendientes del servidor | programador-1 | Integrada (pull request 27), en 1 ciclo de revisión | 2026-12-02 |
| IT-027 Restauración a prueba de bases con datos | programador-2 | Integrada (pull request 28), en 1 ciclo de revisión | 2026-12-02 |
| IT-028 Cierre de TER y CAT en el servidor | programador-1 | Integrada (pull request 30), tras 2 ciclos de revisión | 2026-12-02 |
| IT-029 Cierre de TER y CAT en la interfaz | programador-2 | Integrada (pull request 29), tras 2 ciclos de revisión | 2026-12-02 |
| IT-030 Inventarios en la interfaz | programador-2 | Integrada (pull request 31); bandera `inv` apagada hasta IT-031 | 2026-12-02 |
| IT-032 Catálogo automotriz en la interfaz | programador-2 | Integrada (pull request 32); bandera `aut` apagada hasta su servidor | 2026-12-02 |
| IT-062 Preparar la tienda solo con pantallas | programador-2 | Integrada (pull request 68, `a883a5d2`), tras 2 ciclos de revisión; DEC-172 y DEC-173 | 2026-12-03 |
| IT-057 Pantallas de reportes | programador | Integrada (pull request 61); `rep` encendida | 2026-12-03 |
| IT-066 Efectivo vigente con turnos abiertos | programador | Integrada en paquete (pull request 73) | 2026-12-03 |
| IT-069 Centavos en devoluciones parciales | programador | Integrada en paquete (pull request 73) | 2026-12-03 |
| IT-070 Índice de cotizaciones | programador | Integrada en paquete (pull request 73) | 2026-12-03 |
| IT-071 Dos huecos de pruebas | programador | Integrada en paquete (pull request 73) | 2026-12-03 |
| IT-080 Existencia inicial capturada en pantalla | programador-2 | Integrada (pull request 80) | 2026-12-03 |
| IT-088 Importaciones mayores de 1 MB | programador-1 | Integrada (pull request 81) | 2026-12-03 |
| IT-082, IT-083, IT-087, IT-096, IT-079 Contratos del taller y exportaciones | programador-1 | Integradas en paquete (pull request 84) | 2026-12-03 |
| IT-093, IT-097 Instalar sobre un MySQL existente | programador-2 | Integradas (pull request 83); D7 por decidir | 2026-12-03 |
| IT-095 Foco de la lista compartida | programador-2 | Integrada (pull request 85) | 2026-12-03 |
| IT-084, IT-089 Anticipos del taller y permisos en exportaciones | programador-1 | Integradas en paquete (pull request 86) | 2026-12-03 |
| IT-075 Pendientes de la revisión de IT-064 | programador-1 | Integrada con IT-088 (pull request 81) | 2026-12-03 |
| IT-067 Facturación: contratos neutros | programador-2 | Integrada (pull request 72) | 2026-12-03 |
| IT-078 CRM encendido y recorrido | programador-2 | Integrada (pull request 79) | 2026-12-03 |
| IT-065 Interbloqueo en la carga automotriz | programador-1 | Integrada (pull request 71) | 2026-12-03 |
| IT-064 Facturación: configuración en el servidor | programador-1 | Integrada (pull request 67) | 2026-12-03 |
| IT-068 Facturación: pantallas de configuración, parte 1 | programador-2 | Integrada (pull request 74) | 2026-12-03 |
| IT-076 Parámetros con buscador | programador-2 | Integrada (pull request 77) | 2026-12-03 |
| IT-077 Guiones de control | programador-1 | Integrada (pull request 78) | 2026-12-03 |
| IT-061 Pantallas de CRM | programador | Integrada (pull request 66); `crm` se enciende en IT-078 | 2026-12-03 |
| IT-060 Seguimiento de clientes en el servidor | programador-1 | Integrada (pull request 69, `be7b10ad`), tras 2 ciclos de revisión | 2026-12-03 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Ninguna de las siguientes tiene ficha todavía.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 2b | Espera de la base con reintentos acotados al arrancar; silenciar el ruido de registro de la salud con la base caída; modo «solo verificar» al arrancar en producción (ADR-014, D5); de IT-003: cadena mal escrita dentro del mensaje agrupado, salida limpia en lugar del código 134 y comentario largo en `VerificadorArranque.cs` (por planear; DEC-063, SC-002, DEC-066) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3b | **IT-005 Usuarios y sesión** (ficha `docs/iteraciones/IT-005.md`; plan aprobado por delegación, DEC-071; **en curso**). Tokens opacos con resumen, PBKDF2, bloqueo por intentos, puerto de dispositivo con implementación solo de desarrollo | SPEC-CORE-001, paso 3 | US-CORE-002, US-CORE-003 (servidor) | Iteración de interfaz |
| 4s | **Servidores en paralelo:** COM-001 y AUT-001, conforme se libere capacidad del servidor | IT-037 | — | Entre ellos, IT-040 e IT-041 |
| 4u | **Portal central y sincronización:** SPEC-SYN-002, 003 y 004 aprobadas (DEC-140). **No se programan hasta V1** | V1 | — | — |
| 4y | **Zona horaria por sucursal:** hoy vive en la empresa (`core_empresa.zona_horaria`), y dos sucursales de la misma empresa pueden estar en zonas distintas | IT-034 | — | Antes de la segunda sucursal (V1) |
| 4g | **Al integrar IT-015:** encender `contrasenaInicialGeneradaPorServidor` y `verificarParaDesbloquear`, y repetir la demo (condición del aprobador de IT-016); pedir `q` en `GET /core/usuarios` para la búsqueda. **Guía del largo de contraseña en el cliente** (C2 del aprobador de IT-014): al integrarse IT-015, decidir si la interfaz vuelve a validar de 4 a 8 o deja solo el mensaje del servidor | IT-015 | — | Menos de 1 hora; puede ir en IT-016 si IT-015 llega antes |
| 4h | **Al integrar IT-018** (condiciones del aprobador de IT-017): C1, demo de punta a punta con la bandera encendida; C2, dudas de §5 resueltas en el servidor; C3, encender `pcConParDeClaves` en producción, con dueño y fecha, antes de cualquier despliegue | IT-018 | — | — |
| 4i | **Instalador de sucursal con HTTPS local** (ADR-016 §10; C4): servidor, base, aplicación y certificado local de confianza en cada PC, para Windows y Linux. **Bloquea la demo con el cliente y E1** | ADR-016; NFR-COM-02 | — | Por planear |
| 5b | **Reglas de normalización por paquete** (`reglasNormalizacion`): definir qué pasa con los números ya guardados y con las partes que queden iguales | SPEC-AUT-001, falta precisión | — | IT-048 |
| 5c | **Precisiones de eventos** antes de la sincronización: las cuatro diferencias de la ficha IT-036 (orden de `convertida`, saldo de `fin.credito.bloqueado`, campos de `ven.documento.confirmado` y `excedenteTipo`) | SPEC-SYN-002 §13 | — | IT-036 e IT-050 |
| 5f | **Exportaciones grandes más rápidas:** una hoja de 200,000 filas tarda 149 s en segundo plano porque cada parte salta filas y recalcula los totales; recorrer por llave y calcular los totales una vez. Y que `IArchivosGenerados` acepte un identificador dado, para no dejar un archivo suelto si el proceso muere a media generación | SPEC-REP-001 | — | IT-056 |
| 5g | **Existencia inicial capturada en pantalla** para pocos productos (hoy solo por archivo) y **plantilla descargable del paquete automotriz** (hoy se arma a mano) | SPEC-INV-001 y SPEC-AUT-001 | — | IT-062 |
| 5h | **Devolución de piezas de centavos:** `DevolverVenta.cs` carga el centavo final a la última línea devuelta; si esa línea vale centavos puede quedar negativa y la base la rechaza. Visto por simulación (143 líneas en 70,000 ventas de importes mínimos, ninguna en las normales); falta reproducirlo en el servidor | SPEC-VEN-003 | — | — |
| 5n | **Interbloqueo intermitente en la carga automotriz en segundo plano:** `BR_AUT_005_dos_procesadores_a_la_vez…` falló en la CI (PR 69, 2026-12-03) con `Deadlock found when trying to get lock`; la rama no toca AUT. Reproducir y decidir si el procesador debe reintentar | SPEC-AUT-001 | — | — |
| 5o | **Índice para la consulta de documentos por fecha** (`ven_documento`: empresa, sucursal, fecha local, id) y medir su volumen | SPEC-FIS-001, C1 | — | IT-067 |
| 5i | **Filtros de reportes que faltan:** cliente, producto, categoría y marca de inventario, y motivo de devolución. Necesitan una búsqueda por nombre en TER, CAT y CORE | SPEC-REP-001 §6.1 | — | IT-056 |
| 5j | **Prueba intermitente** en `ventas/cancelar-devolver.spec.ts` («respuesta perdida de un reembolso»): el texto guardado casó una vez con `/206|importe|Efectivo/`, probablemente por un identificador al azar | — | — | — |
| 5k | **Índice para el cierre de cotizaciones convertidas** (`ven_cotizacion` por empresa, sucursal, estado y actualización): hoy 609 ms con 200,000, dentro de la meta | SPEC-CRM-001 | — | IT-060 |
| 5l | **Parámetros sin buscador** (lista larga que solo se acota por módulo, con códigos) y comprobar que `com.almacen_danados` tenga selector | SPEC-CORE-002 | — | IT-062 |
| 5m | **Facturación, menor:** la comparación de «texto no limpio» en `TextosDelComprobante.Validar` no la cubre ninguna prueba; o sobra o falta la prueba | SPEC-FIS-001 | — | IT-064 |
| 6a | **Facturación sin PAC (DEC-167):** después de IT-063 (B) siguen A (contratos neutros en VEN y POS, al terminar IT-060), C (configuración; F20 resuelta con DEC-168; comparte el registro de módulos con IT-060, así que empieza cuando esta termine), P1 (pantallas de configuración), D con P2, y E, F, G y P3. Esperan: H (PAC), I (correo) y J (complemento de pago) | SPEC-FIS-001, aprobada para construir | — | Ver su §6.1, punto 19 |
| 6b | **Taller (E2):** SPEC-TAL-001 a 004 detalladas y conciliadas, en borrador; orden único de 28 iteraciones (SPEC-TAL-001 §H) y 12 contratos que faltan (§F). Preguntas en `docs/cuestionario-taller.md`: 26 para el cliente y 16 para Ortega. Sin respuesta del cliente se pueden programar OC-01 (INV; exige solicitud de cambio a SPEC-INV-001 y DEC-122), OC-02, OC-03 (anticipos, SPEC-VEN-003 ya aprobada) y OC-06 (C1 y C2 resueltas, DEC-169) | SPEC-TAL (borrador) | — | Después de E1 |
| 4s | **Servidor de VEN-001 y POS-001,** con programador-1 al terminar IT-031. En paralelo, con el tercer programador: AUT-001, FIN-001 y COM-001 | Aprobadas (DEC-133) | — | IT-033 |
| 4q | **Archivos de la empresa visibles en todas sus sucursales** (imágenes y documentos) | IT-028 | — | Antes de la segunda sucursal (V1) |
| 4m | **Tercer programador,** recomendado a Ortega el 2026-12-01: reservas por módulo en el backend, ajuste de `CLAUDE.md` y decisión registrada. Si en la primera ola agota el límite de uso sin ganar velocidad, se regresa a dos | IT-031 integrada | — | Aceptado (DEC-128); falta ajustar `CLAUDE.md` y las reservas por módulo |
| 4p | **Instalar sobre un MySQL existente** (menores de IT-027): avisar y pedir confirmación si la base ya tiene datos de otra sucursal o de otra aplicación; no cambiar la contraseña de un usuario que ya existe; limpiar también si llega una señal del sistema. **Mientras tanto, con el cliente se usa el MySQL que pone el instalador** | IT-027 | — | Antes de usar `--mysql existente` con un cliente |
| 4e | **Modo emergencia** (DEC-093, SC-009): ADR-015, que acepta Ortega; definir la entrega; especificación propia; ajustes a SPEC-SYN-001 | ADR-015 | — | Diseño; depende del central (V1) y de la sincronización |
| 4c | **Cascarón, segunda parte** (DEC-088 a; la reautenticación la entrega IT-013). **Lo primero, antes de que el POS maneje dinero:** la terminal revocada (403) no descarta lo capturado: la pantalla queda bloqueada con el aviso de terminal no autorizada (DEC-090). Y la carrera de cierre (la sesión revive si se cierra con la reautenticación en vuelo; viene de `desbloquear`). Retirar el bloqueo por inactividad y su servicio; el bloqueo manual se queda (DEC-092). Le quedan además los menores del revisor de IT-013: la carrera de cierre con la reautenticación en vuelo, el vencimiento inmediato sin cabecera `Date`, las pruebas de M23, M24 y M27, y la bandera de cambio de contraseña. Por planear después de IT-012: al vencer la sesión, reautenticación sin perder lo capturado; mostrar intentos restantes al desbloquear; menú real con `GET /core/sesiones/permisos` (IT-011); servir la aplicación desde el servidor de sucursal; **pantalla de cambio de contraseña obligatorio** cuando el servidor marque `debeCambiarContrasena` (DEC-085, 1; hoy la marca se recibe y no se usa), que depende de la ruta de cambio de contraseña de 4p; nota en el LEEME de que `ng serve` escucha en `localhost` y no en `127.0.0.1` | SPEC-CORE-001, paso 7 | US-CORE-003 | Política de acceso |
| 4w | **Integración continua en Windows** (NFR-COM-02, DEC-085): compilar y probar el servidor en un ejecutor Windows y verificar la zona horaria IANA con `InvariantGlobalization` | — | — | Cualquiera sin `.github/` en común |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear). Incluye el formato de error en 404 y 405, las rutas de administración y la operación de baja definitiva de sucursal (DEC-075) | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |
| — | **IT-007 Mantenimiento de la integración continua del servidor** (ficha `docs/iteraciones/IT-007.md`; **aceptada e integrada**, DEC-077). Pendientes 13 a 15 de IT-001 | — | — | IT-005, IT-006 |
| — | Instalador de sucursal: ruta de migraciones, TLS, servicio del sistema (por planear; depende del sistema operativo, NFR-COM-02) | — | — | Por definir |

El detalle de cada pendiente está en `docs/iteraciones/IT-001.md`, sección "Pendientes y deuda".

## Bloqueos y pendientes para Ortega

1. **Resuelto el 2026-11-30:** ADR-014 aceptado (DEC-066) y su cambio de ORM construido en IT-003 (DEC-069): Entity Framework Core 10 con el proveedor de Microting; arrancar sin migrar es «solo verificar» en producción; identificador en `BINARY(16)`. Rutas mínimas por módulo (DEC-067, SC-004). Siguiente paso: planear la iteración 3.
2. Pendientes de herramientas del frontend (de IT-009): `auditoria.mjs` usa `new URL().pathname`, que falla con rutas con espacios o en Windows, y la caducidad de las excepciones se mide en hora universal. Se atienden en el próximo cambio de `herramientas/`. Regla para fusionar IT-005: siempre con un commit de fusión, nunca con rebase, porque `.gitleaksignore` depende del SHA `b94facb`.
3. Para la aplicación web (IT-002): **resuelto** el 2026-11-30, Node 26.13.1 LTS instalado en `/opt/node` con autorización de Ortega (el Node 12 del sistema queda sin uso).
3. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.

4. Limpieza: borrar los worktrees `/root/wt/IT-001` y `/root/wt/IT-003` y las ramas `iter/IT-001-estructura-backend` e `iter/IT-003-orm-ef10`, locales y en GitHub.

Hecho: IT-001 aceptada e integrada (DEC-064); plan y decisiones D1 a D8 (DEC-061); SDK de .NET 10 en `/opt/dotnet`; reglas de agentes en la raíz; `docker compose` y `gh` instalados; rama publicada y pull request 1 abierto; proveedor de MySQL (DEC-062); salud degradada, error interno y reintentos (DEC-063).
**IT-394 (V1-b F1):** `Modulos/Finanzas/**`, `migrations/fin/0007_*`. **IT-395 (V1-b C1):** `Modulos/Compras/**`, `migrations/com/0003_*` (ver fichas).
**IT-398 (OC-07)** e **IT-399 (OC-08)**: `Modulos/Taller/**` y sus pruebas, en serie tras IT-388 (fichas preparadas, sin lanzar).
**IT-400 (V1-b C2):** `Modulos/Compras/**`, `migrations/com/0004_*` (cotizaciones).
**IT-399 (OC-08)** lanzada sobre IT-398: `Modulos/Taller/**`. **IT-401 (V1-b F2):** `Modulos/Finanzas/**`, `migrations/fin/0009_*`. **IT-402 (V1-b PC1):** `app/compras/requisicion*`, `cotizacion*`, `rutas.ts`, `permisos.ts`, `app/cascaron/menu.ts`.
**IT-404 (V1-b C3):** `Modulos/Compras/**`, `migrations/com/0005_*` (orden). **IT-405 (V1-b PF1):** `app/credito/por-pagar*`, `pago-proveedor*`, `rutas.ts`, `permisos.ts`, `comun-fin.ts`, `app/cascaron/menu.ts`.
**IT-406 (SYN-01, V1-a):** ver su ficha (módulo Sincronización, `Anfitrion.Central`, contratos de §7.2, migración syn/0011, permisos syn.*).
**IT-674 (seguridad de rutas), reserva ampliada (coordinador, 2026-12-15):** además de su prueba nueva, 2 líneas de registro de middleware en `Anfitrion.Sucursal/AnfitrionSucursal.cs` y 2 en `Anfitrion.Central/AnfitrionCentral.cs` (nosniff y sin `Server`).

- 2026-12-15: reserva de IT-679a ampliada a `Pruebas/Integracion/Core/PortalAlcancePruebas.cs` (5 casos nuevos de CP_SYN_80 y sustituir `{usuarioId:guid}` en CP_SYN_81); archivo libre.

- 2026-12-15: reserva de IT-679b ampliada a `Pruebas/Integracion/Core/PortalAlcancePruebas.cs` (casos de CP_SYN_80/81 para las dos rutas nuevas) y `Modulos/Sincronizacion/LEEME.md`. `Compartido/Rutas/RespuestasApi.cs` NO se toca (409 manual en la ruta; el mapeo 409→422 de `activa` y `sucursal_en_linea` queda en pendientes).

- IT-686 (traspasos y solicitudes por el flujo de cambios): reserva en su ficha; Inventarios/Sincronizacion. IT-687 (bandeja de altas urgentes, lectura): ficha escrita, NO lanzar hasta fusionar el PR 517 (comparte PortalAlcancePruebas.cs y catalogo-api.md).

- IT-688 (política de precios F1, lectura): ficha escrita; base main con 521 fusionado (edita PortalAlcancePruebas.cs y catalogo-api.md). IT-689 (pantalla Altas urgentes, frontend): libre de backend; reserva portal.rutas.ts, marco-del-portal.ts, portal.mensajes.ts, portal.config.spec.ts, portal/LEEME.md, nuevos altas-urgentes.*. IT-690 (historial de accesos E1, Core): base main con 516 fusionado.

- IT-691..698 (administración de PCs desde el portal): fichas escritas. Cadena servidor: IT-691 (tronco, base 516+521) → IT-692/693/694 en paralelo → IT-695 (tras IT-690 e IT-691). Frontend IT-696/697/698 se programan ya contra el contrato; sus archivos compartidos (pcs-y-ordenes.ts, portal.mensajes.ts, portal/LEEME.md) se editan al final y se fusionan en serie tras 523.

- IT-701..709 (política de precios en el portal, F2–F6): fichas escritas. Servidor: 521 → IT-688 → IT-701; IT-702 e IT-703 sobre IT-687; IT-704 → IT-705. Pantallas IT-706/707/708/709 se programan ya contra el contrato y se fusionan tras su servidor. Pedidos a IT-688: proporción `internal static` en DiferenciasDeCatalogo y `concepto {codigo,nombre}` en `cat.precios`.

- IT-690: reserva ampliada por el coordinador (DEC-265): Pruebas/Arquitectura/Cuentas/CuentasDeCore.cs (línea de la migración core/0028) y Pruebas/Integracion/Datos/ModeloContraEsquemaPruebas.cs (TablasDeSqlDirecto).

- IT-691: reserva ampliada por el coordinador (DEC-265): Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs (línea de la migración syn/0025). El enlace `porEnlazar` sigue emitiendo órdenes como antes (solo `suspendido` da 409).

- IT-693: reserva ampliada por el coordinador (DEC-265): Modulos/Sincronizacion/Sincronizacion.Contratos/TablasDeSincronizacion.cs (declarar `syn_alta_de_pc_clave`) y Pruebas/Integracion/Sincronizacion/Central/ReactivarPcDesdeElPortalPruebas.cs (IT691_5: `altaPc` ya tiene ejecutor → «cuerpo_no_valido»).

- IT-690: reserva ampliada por el coordinador (DEC-265): Pruebas/Integracion/Sincronizacion/BandejaAlFinalPruebas.cs y Pruebas/Integracion/Transversales/FoliosEventosEIdempotenciaPruebas.cs (y otras pruebas que cuenten eventos de la bandeja y fallen por core.sesion.registrada), para filtrar el evento nuevo de sesión en sus conteos.

- IT-692: reserva ampliada por el coordinador (DEC-265): Pruebas/Integracion/Sincronizacion/Central/ReenvioDePcsPruebas.cs (IT647_1: registrar ahora publica `syn.pc.actualizada`) y otras pruebas que afirmen cero eventos de una PC recién registrada.

- IT-693: reserva ampliada por el coordinador (DEC-265), registro formal: Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs (línea de la migración syn/0026). Con esto la revisión de IT-693 queda en PASA.

- IT-692: reserva ampliada (registro formal): también Pruebas/Integracion/Sincronizacion/Central/SesionDeEmergenciaPruebas.cs (IT609_1 e IT609_5 cuentan ahora los eventos `syn.pc.actualizada` de registrar).

- IT-704: reserva ampliada por el coordinador (DEC-265): Pruebas/Arquitectura/RolesDeOrigenPruebas.cs y Pruebas/Integracion/Transversales/RolesDeOrigenPruebas.cs (excepción de `syn.version.confirmar`, AC_IT053_4) y EXP/02-requirements/permisos.md (fila `syn.version.confirmar`: Administrador de empresa y Gerente de sucursal, DEC-286; AC_IT053_5).

- IT-695: reserva ampliada por el coordinador (DEC-265): Modulos/Sincronizacion/Sincronizacion.Contratos/TablasDeSincronizacion.cs (declarar `syn_pc_rechazo` y `syn_pc_rechazo_recibido`) y Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs (huella de syn/0027). Editarlos al final, tras `git fetch && git merge origin/main`.

- IT-695: reserva ampliada por el coordinador (DEC-265): Pruebas/Integracion/Sincronizacion/EsquemaSincronizacionPruebas.cs (dos literales en orden alfabético: `syn_pc_rechazo`, `syn_pc_rechazo_recibido`; líneas 89 y 148). Editar al final tras `git merge origin/main` (IT-691/693/701/704 también agregan sus tablas).

- IT-709: reserva ampliada por el coordinador (DEC-265): aplicacion/src/app/administracion/administracion.spec.ts (agregar `'versiones-en-espera'` después de `'licencia'` en la lista de rutas hijas).

- **Compartidos de cierre, autorizados para toda la cadena de administración de PCs y política de precios (IT-686 a IT-709) por el coordinador (DEC-265), a editar solo AL FINAL tras `git fetch && git merge origin/main`, conservando ambos lados en cualquier conflicto:** `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs` (línea de la migración propia), `Modulos/Sincronizacion/Sincronizacion.Contratos/TablasDeSincronizacion.cs` y `Pruebas/Integracion/Sincronizacion/EsquemaSincronizacionPruebas.cs` (tablas nuevas, en orden alfabético), `Pruebas/Integracion/Core/PortalAlcancePruebas.cs` (un caso por ruta), `04-architecture/catalogo-api.md` y `Modulos/Sincronizacion/LEEME.md` (filas y resumen). Con esto la revisión de IT-704 (y las que aleguen solo esta reserva) queda en PASA; el LEEME del portal sigue en serie (IT-696/697/698).
- **IT-876b (estado visible y restauración de lotes), reserva 2026-12-25 (Q-013):** migración `inv/0007_lineas_esperadas_de_documentos_en_lotes.sql`, aplicador y `RestauracionDeInventarios` en `Modulos/Inventarios/`, pruebas de integración nuevas de lotes, `Pruebas/Arquitectura/Cuentas/CuentasDeInventarios.cs` (solo la línea de `0007` tras la de `0006`), `LEEME.md` de INV y su ficha. Sin `InventariosModulo.cs`, `LineaBaseDeInventarios.cs` ni `TablasReplicadas`.

- IT-710: reserva ampliada por el coordinador (DEC-265): Modulos/Core/Core.Aplicacion/CasosDeUsoDeSesion.cs y Modulos/Core/Core.Aplicacion/CasosDeUsoDeUsuario.cs (solo las llamadas a `RegistroDeBloqueos.AnotarAsync`, para mover `accesos` antes de `cancelacion` y cumplir CA1068 sin `SuppressMessage`).

- IT-704: reserva ampliada por el coordinador (DEC-265): Pruebas/Integracion/Core/CanalDePeticionesPruebas.cs (AC_IT011_3: las rutas locales nuevas con `{numero:long}`) y cualquier otra prueba de cuentas/rutas/permisos que la CI del PR 540 marque en rojo por las rutas y el permiso de IT-704.

- IT-704: reserva ampliada por el coordinador (DEC-265): Pruebas/Integracion/Transversales/EsquemaCore002Pruebas.cs (AC_IT021_2: la lista esperada de parámetros de core/syn debe incluir `syn.version.confirmar_si_cambian_pct`, sembrado por su migración).

- **IT-713** (programador-1, rama iter/IT-713-comandos-central), reserva: `src/backend/Anfitrion.Central/{ComandosDelCentral.cs, LEEME.md}`, `Anfitrion.Central/AnfitrionCentral.cs` (solo la clase `MigracionesDelCentral`), nuevos `Modulos/Sincronizacion/Sincronizacion.Aplicacion/RespaldoDelCentral.cs`, `Pruebas/Integracion/Sincronizacion/Central/{RespaldoDelCentralPruebas.cs, ComandosDelCentralPruebas.cs}`. Sin migración ni compartidos de cierre.
- **IT-714** (programador-2, rama iter/IT-714-empaquetar-central), reserva: nuevos `instalador/central/empaquetar-central.sh` y `instalador/pruebas/probar-empaquetar-central.sh`. El YAML `.github/workflows/instalador-central.yml` NO se sube (gh sin scope `workflow`): lo redacta en la ficha y lo sube Ortega.
- IT-715 (instalar.sh del central) reservada en su ficha; espera a IT-713 e IT-714. Marca `core_instalacion_marca` del central (SPEC-INS-002 §4.1 punto 4): no entra en V1 de las fichas; se decide en IT-715/717 (DEC-265, coordinador).

- **IT-718** (programador-2, rama iter/IT-718-textos-verosimiles), reserva: `src/backend/herramientas-demo/GeneradorDemo/{Validacion/Validador.cs (solo RC-16), Validacion/ReglasDeConsistencia.cs (solo RC-16), Datos/{textos,terceros,catalogo}.json, DatosDeLaDemo.cs, MaestrosDe{Core,Terceros,Catalogo,Taller}.cs, PreparacionDeSesion.cs, Historial/{Personal,Escenarios,OperacionesDeCrm,OperacionesDeTaller}.cs}`, nuevos `DatosVerosimiles.cs`, pruebas de `GeneradorDemo.Pruebas` listadas en la ficha, `PreparadorDemo.Pruebas/PreparadorPruebas.cs`, `herramientas-demo/LEEME.md` y los documentos `docs/Demo-BD/{usuarios-y-accesos,guion-prueba-10-pasos,escenarios}.md`, `docs/aceptacion/guion-demo-e2.md`, `docs/guia-de-prueba.md`, `refaccionarias-platform/docs/guia-prueba-facturacion.md`. Tarea 6 (RFC y teléfonos) bloqueada hasta que Ortega responda D-RFC y D-TEL.
- **IT-719** (programador-1, rama iter/IT-719-pantallas-con-datos), reserva: ver su ficha (nuevos `MaestrosDePantallas.cs`, `DatosDePantallas.cs`, `Datos/complementos.json`, `Historial/OperacionesDeCredito.cs`, `Historial/OperacionesDePantallas.cs`; existentes `Datos/pantallas.json`, `Maestros.cs`, `Historial/{Historia,ConteosDelHistorial,OperacionesDeAlmacen,OperacionesDeCaja}.cs`, `docs/Demo-BD/{inventario-funcional,catalogo-de-la-base}.md`). EN SERIE tras fusionar IT-718: `Historial/OperacionesDeTaller.cs` y `herramientas-demo/LEEME.md`.

- IT-718: reserva ampliada por el coordinador (DEC-265): `docs/Demo-BD/guia-instalacion-demo.md` (solo los accesos `demo.*` que cita). `instalador/demo/pruebas/*` NO se toca (simulados que no leen la base).

- IT-721 (programador-2, abierta 2026-12-16): reserva `frontend/bibliotecas/ui/tabla/ajuste-filas.ts` (+ spec) y `administracion/bitacora/bitacora.ts` + `bitacora.spec.ts`. Rama `iter/IT-721-bitacora-parpadeo`.

- IT-715 (programador-2, abierta 2026-12-16): reserva `instalador/central/{instalar.sh,lib/central.sh,plantillas/*,descargas-central.txt}`, `instalador/pruebas/probar-central-linux.sh` y una línea de `instalador/linux/instalar.sh`. Rama `iter/IT-715-instalar-central`. Cumple: IT-713 e IT-714 fusionadas.

- IT-712 (programador-1, abierta 2026-12-17): solo pruebas; reserva los cuatro archivos de prueba de IT-692, IT-693, IT-694 e IT-702 (ver su ficha). Rama `iter/IT-712-pruebas-de-borde`. Cumple: 531, 533, 534 y 536 fusionadas.

- IT-716 (programador-2, abierta 2026-12-17): reserva `instalador/central/lib/actualizar.sh` y `instalador/pruebas/probar-central-actualizar.sh` (nuevos). Rama `iter/IT-716-actualizar-central`.
- IT-717 (programador-1, abierta 2026-12-17): reserva `instalador/central/{respaldo.sh,restaurar.sh,desinstalar.sh,alerta-certificado.sh,lib/respaldo-remoto.sh,lib/alerta-certificado.sh,plantillas/respaldo.*,plantillas/alerta-certificado.*,LEEME*}`, `instalador/pruebas/probar-central-{respaldo,desinstalar}.sh` y una línea de `instalador/central/instalar.sh` (D-1). Rama `iter/IT-717-respaldo-central`. Sin choques con IT-716.

- IT-711 (programador-2, abierta 2026-12-17): solo frontend, `cascaron/secciones.ts` y sus especificaciones (ver ficha). Rama `iter/IT-711-riel-confirmar-version`. Cumple: IT-709 fusionada (PR 539).
- IT-711: reserva ampliada con `frontend/aplicacion/src/app/fiscal/rutas.spec.ts` (solo la aserción de prefijosDe, línea ~71; 2026-12-17).
- IT-724 (programador-1, 2026-12-17): `refaccionarias-platform/src/backend/herramientas-demo/**` y `instalador/demo/LEEME.md`. Rama `iter/IT-724-demo-rc14`.
- IT-725 (programador-1, 2026-12-17): `refaccionarias-platform/instalador/linux/instalar.sh`, `instalador/windows/instalar.ps1`, sus lib, `instalador/LEEME.md` y pruebas de `instalador/pruebas/` de esa parte. Rama `iter/IT-725-llave-del-enlace`.

- IT-726 (programador-1, ficha escrita 2026-12-17, lista para lanzar): `instalador/windows/instalar.ps1`, `instalador/windows/lib/comun.ps1` (solo si mueve o agrega la negación de enlaces) e `instalador/pruebas/probar-windows.ps1`. Rama `iter/IT-726-icacls-sin-uniones`. Sin choques: IT-725 fusionada; IT-727a no toca el instalador.
- IT-727a (programador de servidor, ficha escrita 2026-12-17; se lanza al registrar la enmienda E-1 por delegación): ver su ficha (`Core.Contratos/IdentidadDelServidor.cs` y `Core.Aplicacion/IdentidadDelServidor.cs` nuevos, una línea de `CoreModulo.cs`, `Sincronizacion.Aplicacion/{EnlaceDeLaSucursal,CasosDeUsoDelEnlace}.cs`, `Sincronizacion.Api/RutasDelEnlace.cs`, el alta de `Sincronizacion.Infraestructura/Enlace.cs`, `ErroresSincronizacion.cs`, `enlazar-central` de `ComandosDelServidor.cs`, los dos LEEME, la fila del alta de `catalogo-api.md` y las pruebas del alta). Rama `iter/IT-727a-identidad-del-alta`.
- IT-727b (EN CURSO desde 2026-12-18 22:45, rama iter/IT-727b-linea-base, worktree wt/IT-727b): `EnlaceDeLaSucursal.cs`, `EnvioAlCentral.cs`, `LineaBaseDeLaSucursal.cs`, `ComandosDelServidor.cs`, los dos LEEME y sus pruebas (ver ficha).
- IT-727c BLOQUEADA (decisiones D-1 a D-5 para Ortega; enmienda de SPEC-SYN-002 §7.1/§8.6 y SPEC-SYN-003 §7.1): sin reserva.
- IT-729 (programador-1, 2026-12-18, arreglo de main roto por IT-725): `src/backend/herramientas-demo/PreparadorDemo/Preparacion/GuardaDeEntorno.cs` y, si hace falta, `PreparadorDemo.Pruebas/PreparadorPruebas.cs`. Rama `iter/IT-729-guarda-entorno`.
- IT-728 (programador-1, ficha escrita 2026-12-18, lista para lanzar; seguridad, revisión Opus): `instalador/windows/{instalar,respaldo,restaurar,desinstalar,restablecer-limpia}.ps1`, `instalador/windows/lib/comun.ps1` y `instalador/pruebas/{probar-windows,probar-respaldo-windows,probar-restablecer-windows}.ps1`. Rama `iter/IT-728-borrar-copiar-sin-uniones`. No toca `instalador/LEEME.md`.
- IT-730 (programador-1, ficha escrita 2026-12-18, lista para lanzar; simple salvo el envoltorio de `mysqldump`): `instalador/demo/{empaquetar-demo.sh,regenerar-demo.sh,LEEME.md}` y una línea de `src/backend/herramientas-demo/LEEME.md`. Rama `iter/IT-730-demo-macos`. No toca `Volcador.cs` (ya lee `PLATAFORMA_DEMO_MYSQLDUMP`) ni `PreparadorDemo` (IT-729).
- IT-731 (programador-1, ficha escrita 2026-12-18, lista para lanzar; seguridad, revisión Sonnet): `instalador/linux/lib/cifrado.sh`, `instalador/central/{respaldo.sh,instalar.sh,empaquetar-central.sh,lib/actualizar.sh}`, `instalador/central/LEEME.md` (solo si hace falta) e `instalador/pruebas/{probar-central-respaldo,probar-central-actualizar,probar-central-linux,probar-empaquetar-central}.sh`. Rama `iter/IT-731-linux-endurecimientos`. No toca `probar-linux.sh` (es de la sucursal) ni `instalador/LEEME.md`.
- Nota (2026-12-18): IT-727a (PR 561) **sí** modifica `instalador/LEEME.md` (sección de `enlazar-central`), y después IT-727b; ninguna otra ficha lo toca mientras estén abiertas. IT-728, IT-730 e IT-731 son disjuntas entre sí y con IT-727a e IT-729.
- IT-732 (programador-1, ficha escrita 2026-12-18; **BLOQUEADA HASTA APROBAR LA ENMIENDA** `docs/propuestas/enmienda-spec-cat-importacion-impuestos.md`, cambio de SPEC-CAT-001 §5.1; reserva aún no vigente): crear `database/migrations/cat/0007_impuestos_en_la_importacion.sql`, `Pruebas/Integracion/Catalogo/ImportacionConImpuestosPruebas.cs`, `Pruebas/Integracion/Ventas/CambioDeImpuestoPorImportacionPruebas.cs`; modificar `Modulos/Catalogo/Catalogo.Aplicacion/Importaciones.cs`, `Pruebas/Arquitectura/Cuentas/CuentasDeCatalogo.cs`, `Pruebas/Integracion/Catalogo/ImportacionYListasPruebas.cs` (solo el literal de la plantilla), `docs/05-data-model/diccionario-datos.md` (solo `cat_importacion`), `docs/guias/plantillas-importacion/{generar-plantillas.py,08-catalogo-conceptos-y-precios.xlsx,02-impuestos-y-listas-de-precio.xlsx}` y `docs/guias/configuracion-inicial-de-la-sucursal.md`. Carpeta `database/migrations/cat/` solo suya mientras esté abierta. Rama `iter/IT-732-impuestos-en-la-importacion`. Disjunta con IT-727a/b (CORE, SYN, `catalogo-api.md`), IT-728/730/731 (instalador), IT-729/724 (`herramientas-demo`) e IT-721 (frontend).
- IT-735 (EN CURSO 2026-12-20, rama iter/IT-735-endurecimiento-systemd, PR 570): reserva = la de la ficha + `central/desinstalar.sh`, `central/restaurar.sh`, `pruebas/probar-central-desinstalar.sh`, `pruebas/probar-central-respaldo.sh` (ampliada por el coordinador; IT-717 e IT-731 ya fusionadas).

- **Reservas de la noche del 2026-12-20 (fichas escritas, aún sin lanzar; vigentes al lanzar cada una):**
  - IT-736 (programador-1, `iter/IT-736-confirmar-sin-excepcion`): `src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/VersionesEnLaSucursal.cs`, `src/backend/Pruebas/Integracion/Sincronizacion/VersionEnEsperaPruebas.cs`, `src/backend/Pruebas/Arquitectura/RolesDeOrigenPruebas.cs`.
  - IT-737 (programador-1, tras fusionar IT-736, `iter/IT-737-bordes-portal`): `src/backend/Pruebas/Integracion/Sincronizacion/Central/{HistorialDePcPruebas,PublicacionDelPortalPruebas,LatidoConVersionEnEsperaPruebas,BorradorYDiferenciasPruebas}.cs`.
  - IT-738 (programador-2, `iter/IT-738-portal-menores`): `src/frontend/bibliotecas/portal/pantallas/{publicar-version,emergencia}.{ts,spec.ts}`, `src/frontend/aplicacion/src/app/administracion/versiones-en-espera/versiones-en-espera.spec.ts`.
  - IT-739 (programador-2 u otro ligero, `iter/IT-739-servicio-sin-suplantar`): `instalador/windows/instalar.ps1`, `instalador/pruebas/probar-windows.ps1`, `instalador/LEEME.md`.
  - D-1 documentación (sin ficha, agente de documentos): `docs/04-architecture/catalogo-api.md`, `src/backend/Modulos/Catalogo/LEEME.md`, `src/backend/Modulos/Core/LEEME.md`.
  - Las cinco son disjuntas entre sí y con IT-730 (`instalador/demo/**`). IT-736 e IT-737 van en serie (mismo módulo, dos de servidor).
- IT-738 (2026-12-20): reserva ampliada a `publicacion.servicio.ts` (portal) para pasar `campos` del error; sin otra iteración abierta sobre él.
- IT-739 (2026-12-21): reserva ampliada a `pruebas/probar-hallazgos-windows.ps1` y `pruebas/probar-inicializacion-windows.ps1` (extractores por AST) y `probar-windows.ps1` (errores de guiones hijo).
- **Reservas de las fichas del 2026-12-21 (escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/`):**
  - IT-740 (programador-1, `iter/IT-740-auditoria-portal`; tras fusionar D-1/PR 574): `src/backend/Modulos/Core/Core.Aplicacion/Transversales/Bitacora.cs`, `Core.Aplicacion/Portal/AuditoriaDelPortal.cs` (nuevo), `Core.Api/Portal/{RutasDeAuditoriaDelPortal.cs (nuevo), RutasDelPortal.cs}`, `src/backend/Pruebas/Integracion/Core/{PortalAuditoriaPruebas.cs (nuevo), PortalAlcancePruebas.cs}`, `docs/04-architecture/catalogo-api.md`, `src/backend/Modulos/Core/LEEME.md`.
  - IT-741 (programador-1, `iter/IT-741-existencia-portal`; tras fusionar IT-740): `src/backend/Modulos/Inventarios/{Inventarios.Aplicacion/ExistenciaDelPortal.cs, Inventarios.Api/RutasDeExistenciaDelPortal.cs}` (nuevos), `src/backend/Anfitrion.Central/AnfitrionCentral.cs` (solo su mapeo), `src/backend/Pruebas/Integracion/Inventarios/ExistenciaEnElPortalPruebas.cs` (nuevo), `Pruebas/Integracion/Core/PortalAlcancePruebas.cs`, `docs/04-architecture/catalogo-api.md`, `src/backend/Modulos/Inventarios/LEEME.md`.
  - IT-742 (programador-2, `iter/IT-742-pantalla-auditoria`): `src/frontend/bibliotecas/portal/{auditoria.tipos.ts, auditoria.servicio.ts, auditoria.servicio.spec.ts, pantallas/auditoria.ts, pantallas/auditoria.spec.ts}` (nuevos), `portal.rutas.ts`, `pantallas/marco-del-portal.ts`, `index.ts`, `LEEME.md` del portal.
  - IT-743 (agente de documentos, `iter/IT-743-guia-del-portal`): `docs/guias/guia-del-portal.md` (nuevo, en la raíz del repositorio).
  - IT-742 e IT-743 son disjuntas entre sí, con IT-737 (4 pruebas de `Sincronizacion/Central/`), con D-1 y con IT-740/741. IT-740 choca con D-1 (`catalogo-api.md`, `Core/LEEME.md`) y con IT-741 (`PortalAlcancePruebas.cs`, `catalogo-api.md`): van en serie D-1 → IT-740 → IT-741.
- IT-742 (2026-12-21): reserva ampliada a `portal/src/portal.config.spec.ts` (lista exacta de rutas hijas del portal).
- **Reservas de las fichas IT-744 a IT-746 (planificador, 2026-12-21; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/`):**
  - IT-744 (programador-2, `iter/IT-744-pantalla-existencias`; contra el contrato de IT-741, se fusiona después de IT-741): `src/frontend/bibliotecas/portal/{existencias.tipos.ts, existencias.servicio.ts, existencias.servicio.spec.ts, pantallas/existencias.ts, pantallas/existencias.spec.ts}` (nuevos), `portal.rutas.ts`, `pantallas/marco-del-portal.ts`, `index.ts`, `LEEME.md` del portal y `src/frontend/portal/src/portal.config.spec.ts`.
  - IT-745 (programador-1, `iter/IT-745-topes-kestrel`; carril pesado después de IT-741 en la Mac): `src/backend/Pruebas/Integracion/Sincronizacion/Central/TopesDeCuerpoConKestrelPruebas.cs` (nuevo) y `EscenarioCentral.cs` (solo la opción Kestrel). Sin producción.
  - IT-746 (programador-2 u otro ligero, `iter/IT-746-portal-menores-2`): `src/frontend/bibliotecas/portal/{pantallas/emergencia.ts, pantallas/emergencia.spec.ts, pantallas/politica-de-precios.ts, pantallas/politica-de-precios.spec.ts, portal.mensajes.ts}`.
  - Las tres son disjuntas entre sí y con IT-741 (Inventarios, `AnfitrionCentral.cs`, `PortalAlcancePruebas.cs`, `catalogo-api.md`, LEEME de Inventarios).
- **Reservas de las fichas IT-750 a IT-752 (planificador, 2026-12-21, DEC-296; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/` salvo `docs/guias/`):**
  - IT-750 (programador-1, `iter/IT-750-unidad-en-conceptos`): crear `src/backend/Modulos/Fiscal/Fiscal.Dominio/Armado/DescripcionConUnidad.cs`, `src/backend/Pruebas/Unitarias/Fiscal/DescripcionConUnidadPruebas.cs`, `src/backend/Pruebas/Integracion/Fiscal/DetalleDeUnidadEnConceptosPruebas.cs`, `src/backend/Pruebas/Integracion/Taller/DocumentoDeTallerConUnidadPruebas.cs`; modificar `Fiscal.Aplicacion/Comprobantes/SolicitarComprobante.cs`, `Ventas.Contratos/Correcciones.cs` (contrato), `Ventas.Aplicacion/DocumentosPorOrigen.cs`, `Taller.Aplicacion/{CierreTecnico,CobroComplementario}.cs`, `Modulos/{Ventas,Taller,Fiscal}/LEEME.md`. Sin migraciones. Fusión sujeta a P1 y P2 de Ortega.
  - IT-751 (programador de servidor, `iter/IT-751-has-more-cfdi-express`): `src/backend/Modulos/Fiscal/Fiscal.Aplicacion/Proveedores/CfdiExpress/AdaptadorDeCfdiExpress.cs` y `src/backend/Pruebas/Integracion/Fiscal/CfdiExpress/AdaptadorDeCfdiExpressPruebas.cs`.
  - IT-752 (programador-1, `iter/IT-752-impuestos-en-la-importacion`; sustituye a IT-732, cuya reserva nunca fue vigente): crear `database/migrations/cat/0007_impuestos_en_la_importacion.sql` (carpeta `database/migrations/cat/` exclusiva), `src/backend/Pruebas/Integracion/Catalogo/ImportacionConImpuestosPruebas.cs`, `src/backend/Pruebas/Integracion/Ventas/CambioDeImpuestoPorImportacionPruebas.cs`; modificar `Catalogo.Aplicacion/Importaciones.cs`, `Pruebas/Arquitectura/Cuentas/CuentasDeCatalogo.cs`, `Pruebas/Integracion/Catalogo/ImportacionYListasPruebas.cs` (literal), `Modulos/Catalogo/LEEME.md`, `docs/05-data-model/diccionario-datos.md` (solo `cat_importacion` y el parámetro), `docs/guias/plantillas-importacion/{generar-plantillas.py,08-catalogo-conceptos-y-precios.xlsx,02-impuestos-y-listas-de-precio.xlsx}`, `docs/guias/configuracion-inicial-de-la-sucursal.md`.
  - Las tres son disjuntas entre sí (IT-750 tiene `Comprobantes/` y el LEEME de FIS; IT-751 solo el adaptador y su prueba) y con IT-740 a IT-746, IT-749 (frontend de ventas) y el PR 583 (`Sincronizacion/Central/`). Pueden ir las tres en paralelo si la medición lo permite.
- **IT-753 (programador-3 (OpenCode), agente externo; `iter/IT-753-aplicador-crm` en `~/wt/IT-753`; ficha escrita 2026-12-21, compleja, revisor Sonnet; encargo: `docs/herramientas/encargo-opencode.md`).** Reserva, bajo `refaccionarias-platform/src/backend/`: crear `Modulos/Crm/Crm.Aplicacion/Sincronizacion/{AplicadorDeCrm,AplicadorDeCrmTablas}.cs` y `Pruebas/Integracion/Sincronizacion/Central/AplicacionDeCrmPruebas.cs`; modificar `Modulos/Crm/Crm.Aplicacion/{Comun,RevisarTareas}.cs`, `Modulos/Crm/Crm.Api/CrmModulo.cs`, `Modulos/Crm/LEEME.md` y su ficha. **Registro compartido de aplicadores completo y exclusivo hasta que cierre:** `Anfitrion.Central/AnfitrionCentral.cs` y `Anfitrion.Central/Plataforma.Anfitrion.Central.csproj`. Sin migraciones. Disjunta con IT-750 (PR 587) e IT-752 (PR 588).
- **Reservas de las fichas IT-754 a IT-757 (planificador, 2026-12-21; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/`). Disjuntas entre sí, con IT-752 (PR 588) e IT-753 (CRM y `Anfitrion.Central/`); `gh pr list`: solo PR 588, sin coincidencias.**
  - IT-754 (programador-2, Sonnet, compleja, `iter/IT-754-comprobante-con-unidad`): crear `src/backend/Pruebas/Integracion/Caja/ComprobanteConUnidadPruebas.cs`; modificar `src/backend/Modulos/Caja/Caja.Aplicacion/Comprobantes.cs`, `src/backend/Modulos/Caja/LEEME.md`, `docs/08-specifications/pos/SPEC-POS-001-turno-cobro-corte.md` (solo §5.1), `docs/04-architecture/catalogo-api.md` (solo la fila `/pos/comprobantes`), `src/frontend/bibliotecas/nucleo/pos/pos.tipos.ts` (solo `Comprobante`), `src/frontend/aplicacion/src/app/ventas/{impresion.ts, comprobante-carta.ts, comprobante.spec.ts}`. Sin migraciones.
  - IT-755 (programador-2 u otro ligero, Haiku, simple, `iter/IT-755-pantalla-importacion-impuesto`; se fusiona después de PR 588): `src/frontend/aplicacion/src/app/catalogo/{importacion.ts, importacion.spec.ts}`, `src/frontend/bibliotecas/nucleo/catalogo/catalogo.tipos.ts` (solo `Importacion`), `src/frontend/bibliotecas/nucleo/catalogo/catalogo.mensajes.ts` (solo `simulacion_obsoleta` de importación).
  - IT-756 (programador-2, Sonnet, compleja, `iter/IT-756-seleccion-filas-b`): crear `src/frontend/aplicacion/src/app/reportes/tabla-reporte.spec.ts`; modificar `src/frontend/aplicacion/src/app/reportes/{tabla-reporte.ts, tabla-reporte.css}`, `src/frontend/aplicacion/src/app/ventas/{venta-mostrador.ts, venta-mostrador.spec.ts}`, `src/frontend/LEEME.md` (fila `ui-tabla`).
  - IT-757 (programador-1 o tercero de servidor, Sonnet, compleja solo pruebas, `iter/IT-757-403-pcs-portal`): crear `src/backend/Pruebas/Integracion/Sincronizacion/Central/PermisosDeRutasDePcsPruebas.cs`. Nada más.
  - IT-754 e IT-756 son del mismo carril de pantallas pero con archivos disjuntos (`ventas/impresion.ts`, `comprobante*` contra `venta-mostrador*`): pueden ir en paralelo con dos agentes.
- **Reservas de las fichas IT-760 a IT-762 (planificador, 2026-12-21; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/`). Disjuntas entre sí, con IT-753 (CRM y `Anfitrion.Central/`) y con el PR 591 (IT-757):**
  - IT-760 (servidor, Sonnet, compleja solo pruebas, `iter/IT-760-escape-xml-unidad`): crear `src/backend/Pruebas/Integracion/Fiscal/EscapeYTransicionDeUnidadPruebas.cs`. Nada más.
  - IT-761 (servidor, Sonnet, compleja, `iter/IT-761-frescura-existencias`): crear `Core.Contratos/FrescuraDeSucursales.cs` y `Sincronizacion.Aplicacion/FrescuraDeSucursales.cs`; modificar `Sincronizacion.Api/SincronizacionModulo.cs`, `Inventarios.Aplicacion/ExistenciaDelPortal.cs`, `Inventarios.Api/RutasDeExistenciaDelPortal.cs`, `Pruebas/Integracion/Inventarios/ExistenciaEnElPortalPruebas.cs`, `docs/04-architecture/catalogo-api.md` (solo fila `GET /existencias`), LEEME de Inventarios y de Sincronizacion.
  - IT-762 (servidor, Sonnet, compleja solo pruebas, `iter/IT-762-bordes-alta-pc`): crear `src/backend/Pruebas/Integracion/Sincronizacion/Central/AltaDePcBordesPruebas.cs`. Nada más.
- **Reservas de las fichas IT-767 a IT-770 (planificador de pantallas, 2026-12-21; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/src/frontend/`). Disjuntas entre sí, con PR 591/595/596/597/598, IT-753 e IT-763 a IT-766 (servidor):**
  - IT-767 (ligero, Haiku, simple, `iter/IT-767-frescura-en-pantalla`; se fusiona después de PR 598/IT-761): `bibliotecas/portal/{existencias.tipos.ts, pantallas/existencias.ts, pantallas/existencias.spec.ts}`.
  - IT-768 (ligero, Haiku, simple, `iter/IT-768-guarda-accesibilidad`): crear `herramientas/accesibilidad.mjs`; modificar `herramientas/{sucursal-accesibilidad,portal-accesibilidad}.prueba.mjs`, `aplicacion/src/app/credito/{estado-cuenta,estado-cuenta-proveedor}.{ts,spec.ts}`, `aplicacion/src/app/fiscal/factura-consolidada.{ts,spec.ts}`, `aplicacion/src/app/crm/segmento-ficha.ts`.
  - IT-769 (ligero, Haiku, simple, `iter/IT-769-historial-pc-textos`): `bibliotecas/portal/{historial-pc.tipos.ts, pantallas/historial-pc.spec.ts}`.
  - IT-770 (ligero, Haiku, simple solo pruebas, `iter/IT-770-pruebas-portal-pcs`): `bibliotecas/portal/{alta-de-pc.servicio.spec.ts, pantallas/pcs-y-ordenes.spec.ts, pantallas/dialogo-codigo-pc.spec.ts, pantallas/dialogo-alta-pc.spec.ts, pantallas/versiones.spec.ts}`.
- **Reservas de las fichas IT-763 a IT-766 (planificador de servidor, 2026-12-21; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/src/backend/`). Disjuntas entre sí, con IT-753 (CRM y `Anfitrion.Central/`), PR 591/595/596/597/598 (cotejado con `gh pr view --json files`) e IT-767 a IT-770 (frontend). Sin migraciones; ninguna toca `catalogo-api.md`.**
  - IT-763 (servidor, Sonnet, compleja, `iter/IT-763-demo-saldo-favor`): `herramientas-demo/GeneradorDemo/Validacion/{ReglasDeConsistencia.cs, Validador.cs}`, `herramientas-demo/GeneradorDemo.Pruebas/Validacion/ReglasDeConsistenciaPruebas.cs`, `herramientas-demo/GeneradorDemo/Datos/{complementos.json, pantallas.json}`, `herramientas-demo/GeneradorDemo/Historial/OperacionesDeTaller.cs` (solo el comentario de `AplicaSaldoFavor`), `herramientas-demo/LEEME.md`. **Ampliada por el coordinador el 2026-12-22 (archivos libres, una línea cada uno): `herramientas-demo/GeneradorDemo.Pruebas/Validacion/PantallasJsonPruebas.cs` y `herramientas-demo/GeneradorDemo.Pruebas/Historial/PantallasDelHistorialPruebas.cs`.**
  - IT-764 (servidor, Sonnet, compleja solo pruebas, `iter/IT-764-bordes-taller`): crear `Pruebas/Integracion/Taller/BordesDeTallerPruebas.cs`. Nada más.
  - IT-765 (servidor, Sonnet, compleja solo pruebas, `iter/IT-765-topes-usuarios-por-lugar`): crear `Pruebas/Integracion/Core/TopesDeUsuariosPorLugarPruebas.cs`. Nada más.
  - IT-766 (servidor, Sonnet, compleja, `iter/IT-766-bandeja-altas-por-lote`): `Modulos/Catalogo/Catalogo.Aplicacion/RevisionDeAltasUrgentes.cs` (solo `CompletarAsync` y ayudantes privados), `Pruebas/Integracion/Catalogo/AltasUrgentesEnElPortalPruebas.cs`.
- **Reservas de las fichas IT-771 a IT-775 (planificador, 2026-12-21; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/`). Disjuntas entre sí, con IT-753 (CRM y `Anfitrion.Central/`), IT-761/PR 598, IT-763, IT-767 y PR 591, 595–604 (cotejado con `gh pr view --json files`). Sin migraciones; ninguna toca `catalogo-api.md`.**
  - IT-771 (pantallas/herramientas, Sonnet, compleja, `iter/IT-771-recorrido-taller`): crear `src/frontend/herramientas/recorrido/{taller.mjs, navegador/taller.mjs}`; modificar `src/frontend/herramientas/recorrido/recorrido.mjs` (registro de `taller`), `src/frontend/herramientas/recorrido/sembrar.mjs` (solo siembra común de taller) y `/.github/workflows/recorridos.yml` (fila de la matriz).
  - IT-772 (pantallas/herramientas, Sonnet, compleja, `iter/IT-772-teclado-cobro-pendiente`): modificar `src/frontend/herramientas/recorrido/{teclado.mjs, navegador/teclado.mjs}`.
  - IT-773 (servidor, Sonnet, compleja solo pruebas, `iter/IT-773-traspaso-dos-bases`): crear `src/backend/Pruebas/Integracion/Sincronizacion/Central/TraspasoEnRedConDosBasesPruebas.cs`. Nada más.
  - IT-774 (servidor, Sonnet, compleja solo pruebas, `iter/IT-774-llaves-foraneas`): crear `src/backend/Pruebas/Integracion/Migraciones/LlavesForaneasDeclaradasPruebas.cs`. Nada más.
  - IT-775 (servidor, Sonnet, compleja solo pruebas, `iter/IT-775-volumen-historial-pc`): crear `src/backend/Pruebas/Integracion/Sincronizacion/Central/VolumenDeHistorialDePcPruebas.cs`. Nada más.
- **Reservas de las fichas IT-777 a IT-780 (planificador, 2026-12-22; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/`). Disjuntas entre sí y con las abiertas: PR 606 (IT-773), PR 609 (IT-772), PR 611 (IT-776b), IT-763 (demo), IT-771 (recorrido de taller) e IT-764b (mutaciones de Taller). Solo IT-777 tiene migraciones.**
  - IT-777 (servidor, Sonnet, compleja, `iter/IT-777-llaves-inv-cat-ter-crm-rep`): crear `database/migrations/{inv,cat,crm,rep}/<siguiente>_llaves_foraneas.sql` (y `ter/` solo si hace falta); modificar `src/backend/Pruebas/Integracion/Migraciones/LlavesForaneasDeclaradasPruebas.cs`, `src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe{Inventarios,Catalogo,Crm,Reportes,Terceros}.cs` (lista de migraciones) y `docs/05-data-model/diccionario-datos.md` (solo las filas de sus 15 columnas). Las tandas siguientes de llaves van en serie detrás (comparten la prueba guardiana).
  - IT-778 (servidor, Sonnet, compleja solo pruebas, `iter/IT-778-pi-inv-01-03`): crear `src/backend/Pruebas/Integracion/Inventarios/IntegracionLiteralInventarioUnoPruebas.cs`. Nada más.
  - IT-779 (servidor, Sonnet, compleja solo pruebas, `iter/IT-779-pi-inv-04-06`): crear `src/backend/Pruebas/Integracion/Inventarios/IntegracionLiteralInventarioDosPruebas.cs`. Nada más.
  - IT-780 (servidor, Sonnet, compleja solo pruebas, `iter/IT-780-abono-contra-tope`): crear `src/backend/Pruebas/Integracion/Sincronizacion/Central/AbonoContraElTopeDeFilasPruebas.cs`. Nada más.
- **Reservas de las fichas IT-783 e IT-784 (planificador, 2026-12-22; escritas, sin lanzar; para OpenCode en serie; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/src/backend/`). Disjuntas entre sí y con los PR 609, 612, 616 (IT-777), 618 (IT-782), 619 (IT-753) e IT-780 (cotejado con `gh pr view --json files`). Sin migraciones; ninguna toca `catalogo-api.md`, `AnfitrionCentral.cs` ni el `.csproj` del central.**
  - IT-783 (OpenCode, compleja, `iter/IT-783-linea-base-crm`; **tras fusionar PR 619**): crear `Modulos/Crm/Crm.Aplicacion/Sincronizacion/LineaBaseDeCrm.cs` y `Pruebas/Integracion/Sincronizacion/Central/LineaBaseDeCrmPruebas.cs`; modificar `Modulos/Crm/Crm.Api/CrmModulo.cs` (solo `RegistrarParaElCentral`), `Modulos/Crm/Crm.Aplicacion/Sincronizacion/{AplicadorDeCrm.cs, AplicadorDeCrmTablas.cs}` (solo el ayudante del sufijo) y `Modulos/Crm/LEEME.md`.
  - IT-784 (OpenCode, compleja, `iter/IT-784-comandos-central-sin-fugas`; sin dependencia): modificar `Anfitrion.Central/{ComandosDelCentral.cs, LEEME.md}` y `Pruebas/Integracion/Sincronizacion/Central/{ComandosDelCentralPruebas.cs, RespaldoDelCentralPruebas.cs}` (solo agregar).
- **Reservas de las fichas IT-785 a IT-787 (planificador, 2026-12-22; escritas, sin lanzar; pruebas de servidor de dinero; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/src/backend/`). Disjuntas entre sí (carpetas `Ventas/`, `Caja/` y `Compras/`) y con IT-777/PR 616, IT-780, IT-783, IT-784, IT-763 y PR 609, 612, 619, 620. Sin migraciones; ninguna toca `catalogo-api.md` ni producto.**
  - IT-785 (servidor, Sonnet, compleja solo pruebas, `iter/IT-785-anticipos-concurrentes`): crear `Pruebas/Integracion/Ventas/AnticiposConcurrentesPruebas.cs`. Nada más.
  - IT-786 (servidor, Sonnet, compleja solo pruebas, `iter/IT-786-caja-efectivo-concurrente`): crear `Pruebas/Integracion/Caja/ReversaDeAbonoYEfectivoConcurrentesPruebas.cs`. Nada más.
  - IT-787 (servidor, Sonnet, compleja solo pruebas, `iter/IT-787-proveedor-concurrente`): crear `Pruebas/Integracion/Compras/DocumentoProveedorYPagoConcurrentesPruebas.cs`. Nada más.
- **Reservas de las fichas IT-788 a IT-791 (planificador, 2026-12-22; escritas, sin lanzar; vigentes al lanzar cada una). Disjuntas entre sí y con IT-777, IT-780, IT-783, IT-784, IT-763, IT-785 a 787 y los PR 609, 612, 616, 619. No tocan `app/ventas/pendientes*`, `app/taller/**`, `cascaron`, `herramientas/recorrido/**`, migraciones ni `catalogo-api.md`.**
  - IT-788 (documentación, Haiku, simple, `iter/IT-788-documentacion-atrasada`): modificar `docs/pendientes-por-construir.md` (viñeta de la línea 72 y, solo si hay prueba, las de IT-688/702/705/737), `refaccionarias-platform/src/backend/Modulos/Taller/LEEME.md` (dos líneas: entidad `tal_hallazgo`) y `docs/estado-por-modulo.md` (corte nuevo).
  - IT-789 (pantallas, Sonnet, compleja, `iter/IT-789-teclado-credito`): crear `refaccionarias-platform/src/frontend/aplicacion/src/app/credito/teclado.spec.ts`. Nada más.
  - IT-790 (pantallas, Sonnet, compleja, `iter/IT-790-teclado-compras`): crear `refaccionarias-platform/src/frontend/aplicacion/src/app/compras/teclado.spec.ts`. Nada más.
  - IT-791 (servidor, Sonnet, compleja solo pruebas, `iter/IT-791-cp-rep-literales`): crear `refaccionarias-platform/src/backend/Pruebas/Integracion/Reportes/CasosLiteralesDeReportesPruebas.cs`. Nada más.
- **Reserva de la ficha IT-792 (planificador, 2026-12-22; escrita, sin lanzar; vigente al lanzarla; rutas bajo `refaccionarias-platform/src/backend/`). Disjunta con IT-777/PR 616, IT-780, IT-783 a IT-791 y los PR 609, 612, 619, 621 a 627. Sin migraciones; no toca producto ni `catalogo-api.md`.**
  - IT-792 (OpenCode, compleja solo pruebas, `iter/IT-792-ter-edicion-clasificaciones-tipos`; sin dependencia): crear `Pruebas/Integracion/Terceros/EdicionDeClasificacionesYTiposPruebas.cs`. Nada más.
- **Reservas de las fichas IT-793 a IT-795 (planificador, 2026-12-22; escritas, sin lanzar; vigentes al lanzar cada una). Disjuntas entre sí y con IT-777, IT-780, IT-783 a IT-792, IT-763 y PR 609, 612, 616, 619, 621 a 631.**
  - IT-793 (pantallas, Sonnet, compleja, `iter/IT-793-teclado-fiscal`): crear `refaccionarias-platform/src/frontend/aplicacion/src/app/fiscal/teclado.spec.ts`. Nada más.
  - IT-794 (servidor, Sonnet, compleja solo pruebas, `iter/IT-794-crm-concurrencia`): crear `refaccionarias-platform/src/backend/Pruebas/Integracion/Crm/ProspectosYEtapasConcurrentesPruebas.cs`. Nada más.
  - IT-795 (pantallas, Sonnet, compleja, `iter/IT-795-teclado-terceros`): crear `refaccionarias-platform/src/frontend/aplicacion/src/app/terceros/teclado.spec.ts`. Nada más.
- **Reserva de la ficha IT-796 (planificador, 2026-12-22; escrita, sin lanzar; vigente al lanzarla; rutas bajo `refaccionarias-platform/src/backend/`). Disjunta con los PR abiertos salvo el archivo de pruebas del PR 629, que incorpora (el PR 629 se cierra al fusionar IT-796). Sin migraciones.**
  - IT-796 (servidor, Sonnet, compleja, `iter/IT-796-orden-eventos-central`): modificar `Modulos/Sincronizacion/Sincronizacion.Aplicacion/AplicacionEnElCentral.cs` (solo `LeerEventosAsync`) y `RecuperacionEnElCentral.cs` (solo si `EXPLAIN` muestra filesort); crear `Pruebas/Integracion/Sincronizacion/Central/{OrdenDeEventosDeLaOperacionPruebas.cs, AbonoContraElTopeDeFilasPruebas.cs}` y `docs/iteraciones/IT-780.md` (los dos últimos por cherry-pick del PR 629).
- **Reservas de las fichas IT-797 e IT-798 (planificador, 2026-12-22; escritas, sin lanzar; vigentes al lanzar cada una). Disjuntas entre sí y con IT-783, IT-792, IT-795, IT-796 y PR 609, 612, 616, 622, 623, 629, 631, 635 a 637.**
  - IT-797 (servidor, VPS, compleja solo pruebas, `iter/IT-797-taller-surtido-concurrente`): crear `refaccionarias-platform/src/backend/Pruebas/Integracion/Taller/SurtidoConcurrentePruebas.cs`. Nada más.
  - IT-798 (servidor, VPS, compleja solo pruebas, `iter/IT-798-inv-ajustes-concurrentes`): crear `refaccionarias-platform/src/backend/Pruebas/Integracion/Inventarios/AjustesConcurrentesPruebas.cs`. Nada más.
- **Reservas de las fichas IT-799 a IT-801 (planificador, 2026-12-22; escritas, sin lanzar; vigentes al lanzar cada una; rutas bajo `refaccionarias-platform/src/backend/`). Disjuntas entre sí y con IT-783, IT-792, IT-795, IT-796, IT-797, IT-798 y los PR 616, 622, 623, 629, 631, 635 a 640. Sin migraciones; no tocan producto salvo IT-799.**
  - IT-799 (OpenCode, compleja, `iter/IT-799-mensaje-seguro-formas`): modificar `Anfitrion.Central/ComandosDelCentral.cs` (solo `FormasDeLaCadena` y `MensajeSeguro`) y `Pruebas/Integracion/Sincronizacion/Central/ComandosDelCentralPruebas.cs` (solo agregar).
  - IT-800 (OpenCode, compleja solo pruebas, `iter/IT-800-aut-activar-descartar-a-la-vez`): crear `Pruebas/Integracion/Automotriz/ActivarYDescartarALaVezPruebas.cs`. Nada más.
  - IT-801 (VPS, compleja solo pruebas, `iter/IT-801-com-cancelar-y-recibir-a-la-vez`): crear `Pruebas/Integracion/Compras/CancelarYRecibirALaVezPruebas.cs`. Nada más.
- **Reservas de las fichas IT-802 a IT-805 (planificador, 2026-12-22; escritas, sin lanzar; vigentes al lanzar cada una; para el VPS; rutas bajo `refaccionarias-platform/src/backend/`). Disjuntas entre sí (salvo IT-805, en serie tras IT-804) y con los PR 616, 622, 623, 629, 631, 635 a 641 e IT-799 a IT-801 (cotejado con `gh pr diff --name-only`). Sin migraciones; ninguna toca `catalogo-api.md`, `Anfitrion.Central/**` ni `Pruebas/Arquitectura/Cuentas/**`.**
  - IT-802 (VPS, compleja, `iter/IT-802-portal-adoptar-unir`): crear `Pruebas/Integracion/Catalogo/AdoptarYUnirEnElPortalPruebas.cs`; modificar `Modulos/Catalogo/Catalogo.Api/RutasDeAltasUrgentesDelPortal.cs`, `Modulos/Catalogo/Catalogo.Aplicacion/RevisionDeAltasUrgentes.cs` (solo la regla del sustituto en `UnirAsync`) y `Modulos/Catalogo/LEEME.md`.
  - IT-803 (VPS, compleja, `iter/IT-803-ingresos-del-taller`): crear `Modulos/Ventas/Ventas.Contratos/IngresosPorOrigen.cs`, `Modulos/Ventas/Ventas.Aplicacion/IngresosPorOrigenParaReportes.cs`, `Pruebas/Integracion/Reportes/IngresosDelTallerPruebas.cs`; modificar `Modulos/Ventas/Ventas.Api/VentasModulo.cs` (una línea), `Modulos/Taller/Taller.Contratos/ConsultasTaller.cs`, `Modulos/Taller/Taller.Aplicacion/ConsultasTaller.cs`, `Modulos/Reportes/Reportes.Dominio/ReportesDeTallerDefinidos.cs`, `Modulos/Reportes/Reportes.Aplicacion/ReportesDeTaller.cs`, `Modulos/Reportes/Reportes.Api/ReportesModulo.cs` (dos líneas), `Modulos/Reportes/LEEME.md` y `Modulos/Ventas/LEEME.md`. No `Modulos/Taller/LEEME.md` (PR 622).
  - IT-804 (VPS, compleja, `iter/IT-804-portal-invitaciones`): crear `Modulos/Core/Core.Aplicacion/Portal/InvitacionesDelPortal.cs`, `Pruebas/Integracion/Core/PortalInvitacionesPruebas.cs`; modificar `Modulos/Core/Core.Api/Portal/RutasDelPortal.cs`, `Modulos/Core/Core.Dominio/Portal/AccesoDelPortal.cs` (solo `ErroresDelPortal`) y `Modulos/Core/LEEME.md`.
  - IT-805 (VPS, compleja, `iter/IT-805-portal-mis-factores`; **tras fusionar IT-804**): crear `Modulos/Core/Core.Aplicacion/Portal/FactoresDelPortal.cs`, `Pruebas/Integracion/Core/PortalFactoresPruebas.cs`; modificar `Modulos/Core/Core.Api/Portal/RutasDelPortal.cs`, `Modulos/Core/Core.Dominio/Portal/AccesoDelPortal.cs` (solo `ErroresDelPortal`), `Modulos/Core/Core.Aplicacion/Portal/AccesoAlPortal.cs` (solo la consulta de `ConfirmarSegundoFactor`) y `Modulos/Core/LEEME.md`.
- **Reservas de las fichas IT-807 a IT-810 (planificador, 2026-12-23; escritas, sin lanzar; vigentes al lanzar cada una). Disjuntas entre sí y con los PR 623, 636, 637, 639 a 642 e IT-799 a IT-806 (cotejado con `gh pr diff --name-only`). Sin migraciones.**
  - IT-807 (OpenCode, compleja, `iter/IT-807-respuestas-emergencia-409`; rutas bajo `refaccionarias-platform/src/backend/`): modificar `Compartido/Rutas/RespuestasApi.cs` (solo `EsConflicto`; archivo compartido: nadie más mientras esté abierta), `Modulos/Sincronizacion/Sincronizacion.Api/RutasDeEmergenciaDelPortal.cs` (solo líneas 151-154) y `Pruebas/Unitarias/Compartido/ConflictosDeRespuestaPruebas.cs` (solo agregar).
  - IT-808 (OpenCode, compleja solo pruebas, `iter/IT-808-orden-bloqueo-proveedor`): crear `refaccionarias-platform/src/backend/Pruebas/Integracion/Finanzas/OrdenDeBloqueosProveedorPruebas.cs`. Nada más.
  - IT-809 (programador-2, simple, `iter/IT-809-foco-cambio-propietario`; rutas bajo `refaccionarias-platform/src/frontend/aplicacion/src/app/`): modificar `terceros/unidades.ts`, `terceros/unidades.spec.ts` (solo agregar) y `terceros/teclado.spec.ts` (solo quitar `focoRoto`).
  - IT-810 (programador-2, simple, `iter/IT-810-foco-tras-releer`; mismas rutas): modificar `catalogo/{fuera-de-politica,politicas-sucursal,precios-sucursal}.ts`, `crm/{etapas,segmentos}.ts` y sus `.spec.ts` (solo agregar).
  - IT-811 (programador-1, compleja, `iter/IT-811-eventos-informativos-del-central`; ficha escrita 2026-12-23, sin lanzar; DEC-299; rutas bajo `refaccionarias-platform/src/backend/`): modificar `Modulos/Sincronizacion/Sincronizacion.Aplicacion/AplicacionEnElCentral.cs` (solo `TiposInformativos`) y `Modulos/Sincronizacion/LEEME.md` (solo agregar); crear `Pruebas/Integracion/Sincronizacion/Central/EventosInformativosDelCentralPruebas.cs`. Sin migración. Disjunta con los PR 623, 636, 637, 640 a 644.
- **IT-810 ampliada por el coordinador (2026-12-23):** se agrega `refaccionarias-platform/src/frontend/aplicacion/src/app/crm/etapas.ts` (solo `conservarFilas`); archivo libre.
- **Reservas de IT-812 a IT-814 (coordinador refac4, 2026-12-23; plan del planificador aprobado por DEC-265; rutas bajo `refaccionarias-platform/src/`). Disjuntas entre sí y con los PR 637, 642, 643, 646, 647 y 648.**
  - IT-812 (programador-1, compleja solo pruebas, dinero, `iter/IT-812-menores-it786-it801`): `backend/Pruebas/Integracion/Caja/ReversaDeAbonoYEfectivoConcurrentesPruebas.cs` y `backend/Pruebas/Integracion/Compras/CancelarYRecibirALaVezPruebas.cs` (solo IT801_3) y `docs/iteraciones/IT-812.md`. Mutaciones M1–M4 del plan.
  - IT-813 (programador-1, compleja solo pruebas, `iter/IT-813-dos-desenlaces-concurrencia`; se lanza tras IT-812): `backend/Pruebas/Integracion/{Ventas/AnticiposConcurrentesPruebas,Compras/DocumentoProveedorYPagoConcurrentesPruebas,Taller/SurtidoConcurrentePruebas,Inventarios/AjustesConcurrentesPruebas}.cs` y `docs/iteraciones/IT-813.md`.
  - IT-814 (programador-2, simple, `iter/IT-814-versiones-espera-y-leeme-terceros`): `frontend/aplicacion/src/app/administracion/versiones-en-espera/versiones-en-espera.spec.ts` (solo agregar), `.../versiones-en-espera/LEEME.md` (nuevo), `frontend/aplicacion/src/app/terceros/LEEME.md` (solo agregar) y `docs/iteraciones/IT-814.md`.
  - IT-811b (programador-1, sobre el PR 647, rama `iter/IT-811-eventos-informativos-del-central`): agregar `IT811_6` (mayúsculas) a `backend/Pruebas/Integracion/Sincronizacion/Central/EventosInformativosDelCentralPruebas.cs`.
- **Reservas de IT-815 a IT-818 (coordinador refac4, 2026-12-23; plan del planificador aprobado por DEC-265; rutas bajo `refaccionarias-platform/src/frontend/`). Disjuntas entre sí y con los PR 637, 642, 643, 646, 647, 648, 650 y 651.**
  - IT-815 (programador-2, compleja, `iter/IT-815-portal-adoptar-unir-pantalla`): modificar `bibliotecas/portal/{altas-urgentes.servicio.ts,altas-urgentes.servicio.spec.ts,altas-urgentes.tipos.ts,portal.mensajes.ts (solo agregar),LEEME.md}` y `bibliotecas/portal/pantallas/{altas-urgentes.ts,altas-urgentes.spec.ts}`; crear `bibliotecas/portal/pantallas/resolver-alta-urgente.{ts,spec.ts}`; `docs/iteraciones/IT-815.md`. Decisión (DEC-265): el sustituto de «Unir» se elige solo de `chocaCon` del detalle; si viene vacío, «Unir» se desactiva con motivo.
  - IT-816 (programador-2, compleja solo pruebas, `iter/IT-816-teclado-catalogo`): crear `aplicacion/src/app/catalogo/teclado.spec.ts`. Políticas y precios de sucursal en `it.skip` hasta fusionar el PR 646.
  - IT-817 (CRM, tras fusionar el PR 646): crear `aplicacion/src/app/crm/teclado.spec.ts`.
  - IT-818 (Automotriz): crear `aplicacion/src/app/automotriz/teclado.spec.ts`. IT-816 a IT-818 parten de `main` actualizado si se fusiona antes el PR 648.
- **Ampliación de reserva de IT-804 (coordinador refac4, 2026-12-23, R-001 al VPS, DEC-265):** `backend/Pruebas/Integracion/Core/PortalAlcancePruebas.cs` y `backend/Pruebas/Integracion/Anfitrion/CoberturaDeSeguridadDeRutasPruebas.cs`, solo agregar casos de `GET /invitaciones` y `DELETE /invitaciones/{id}`. Verificado: ningún PR abierto los toca.
- **Reservas de IT-817 e IT-820 (coordinador refac4, 2026-12-23, tras fusionar el PR 646; rutas bajo `refaccionarias-platform/src/frontend/aplicacion/src/app/`).**
  - IT-817 (programador-2, compleja solo pruebas, `iter/IT-817-teclado-crm`): crear `crm/teclado.spec.ts` y `docs/iteraciones/IT-817.md`. Paneles: oportunidad-nueva, etapa-ficha, segmento-ficha, panel-tarea, segmento-etiquetas, selector-responsable.
  - IT-820 (programador-2, compleja, `iter/IT-820-guardia-politica-sucursal`; DEC-265, defecto hallado por IT-816): modificar `catalogo/politica-sucursal-formulario.ts` (guardia de envío en curso, como en margen mínimo), `catalogo/teclado.spec.ts` (quitar `focoRoto` de los dos casos de sucursal y `dobleEnvioRoto`) y el spec del formulario si existe; `docs/iteraciones/IT-820.md`. Disjunta de IT-817.
- **Reservas de IT-821 a IT-824 (coordinador refac4, 2026-12-23, DEC-265; planificador Opus; verificadas disjuntas de los PR abiertos).** Rutas bajo `refaccionarias-platform/src/`.
  - IT-821 (programador-1, compleja solo pruebas, `iter/IT-821-caja-huecos-reversa`): `backend/Pruebas/Integracion/Caja/ReversaDeAbonoYEfectivoConcurrentesPruebas.cs` y `docs/iteraciones/IT-821.md`.
  - IT-822 (programador-1, compleja solo pruebas, `iter/IT-822-permisos-pcs-ordenes`): crear `backend/Pruebas/Integracion/Sincronizacion/Central/PermisosDeRutasDePcsYOrdenesPruebas.cs` y la ficha.
  - IT-823 (programador-1, compleja solo pruebas, `iter/IT-823-dos-desenlaces-dinero`): `backend/Pruebas/Integracion/Caja/CobroPruebas.cs`, `Caja/TanteoYCarrerasDelCortePruebas.cs`, `Finanzas/ReversaPruebas.cs` (solo aserciones) y la ficha.
  - IT-824 (programador-2, compleja solo prueba de pantalla, `iter/IT-824-teclado-taller`): crear `frontend/aplicacion/src/app/taller/teclado.spec.ts` y la ficha.
- **Reservas de IT-825 (VPS) e IT-826 (OpenCode) (coordinador refac4, 2026-12-23, DEC-265).** IT-825 (`iter/IT-825-enlace-activo-y-alta-pc`): `backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/CambiosYOrdenesEnElCentral.cs`, `ErroresSincronizacion` (solo agregar), `AltaDePcDelPortal.cs`, `backend/Pruebas/Integracion/Sincronizacion/Central/OrdenesSinEnlaceActivoPruebas.cs` (nuevo), `AltaDePcDesdeElPortalPruebas.cs` (solo agregar), fila de `catalogo-api.md`. IT-826 (`iter/IT-826-llaves-ven`): `database/migrations/ven/0018_llaves_foraneas.sql` (nuevo), `backend/Pruebas/Integracion/Migraciones/LlavesForaneasDeclaradasPruebas.cs`, `backend/Pruebas/Arquitectura/Cuentas/CuentasDeVentas.cs`, `diccionario-datos.md` (solo filas de VEN).
- **Ampliación de reserva de IT-825 (coordinador refac4, 2026-12-23, R-003 al VPS, DEC-265):** `refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Api/AlcanceDePcsDelPortal.cs`, solo la condición `|| error.Codigo == ErroresSincronizacion.CodigoEnlaceNoActivo` en `Error` (409). Ningún PR abierto lo toca.
- **Ampliación de reserva de IT-817 (coordinador refac4, 2026-12-23, DEC-265):** `refaccionarias-platform/src/frontend/aplicacion/src/app/crm/etapas.spec.ts`, solo tiempos (testTimeout y tope de `vi.waitFor`; inestable en Windows y Linux). Ningún PR abierto lo toca.
- **Reserva de IT-827 (coordinador refac4, 2026-12-23, DEC-265; menor de la revisión de IT-822):** programador-1, compleja solo pruebas, `iter/IT-827-permisos-portal-restantes`: crear `refaccionarias-platform/src/backend/Pruebas/Integracion/Sincronizacion/Central/PermisosDeRutasRestantesDelPortalPruebas.cs` y `docs/iteraciones/IT-827.md`. Disjunta de IT-804 (PortalAlcancePruebas y CoberturaDeSeguridad).
- **Reservas de IT-828 (local) e IT-829 (VPS) (coordinador refac4, 2026-12-23, DEC-265; DEC-303).** IT-828 (programador-1, `iter/IT-828-consolidado-con-taller`): crear `backend/Pruebas/Integracion/Fiscal/ConsolidadoConDocumentoPorOrigenPruebas.cs`. IT-829 (VPS, `iter/IT-829-lista-documentos-con-unidad`): `backend/Modulos/Ventas/Ventas.Aplicacion/Documentos.cs`, `Ventas.Api/RutasDeVentas.cs`, `backend/Pruebas/Integracion/Ventas/ContratoYVolumenDeVentasPruebas.cs`, `ListaDeDocumentosConUnidadPruebas.cs` (nuevo); `catalogo-api.md` y `Ventas/LEEME.md` solo tras fusionar los PR 663 y 656. IT-830 (pantalla del consolidado: columna y filtro de unidad; depende de IT-829 y del PR 648) sin lanzar.
- **Reservas de IT-831 a IT-834 (coordinador refac4, 2026-12-23; DEC-304/305; propuesta D9).** Rutas bajo `refaccionarias-platform/src/backend/` salvo indicación. IT-831 (VPS, `iter/IT-831-folios-avanzar-hasta`): `Modulos/Core/Core.Contratos/Transversales.cs` (solo agregar el método), `Modulos/Core/Core.Aplicacion/Transversales/Folios.cs`, `Pruebas/Integracion/Core/AvanzarFoliosPruebas.cs` (nuevo). IT-832 (OpenCode, `iter/IT-832-cat-eventos-con-filas`): `Modulos/Catalogo/Catalogo.Aplicacion/Sincronizacion/*`, registro del módulo de Catálogo, `Pruebas/Integracion/Catalogo/EventosDeCatalogoConFilasPruebas.cs` (nuevo). IT-833 (OpenCode, `iter/IT-833-pos-eventos-con-filas`): `Modulos/Caja/Caja.Aplicacion/Sincronizacion/*`, registro del módulo de Caja, `Pruebas/Integracion/Caja/EventosDeCajaConFilasPruebas.cs` (nuevo). IT-834 (local programador-1, `iter/IT-834-ter-duplicado-con-marca`): migración nueva en `database/migrations/ter/`, `Terceros.Aplicacion/Sincronizacion/AplicadorDeTerceros.cs`, archivo de la línea base de terceros y pruebas nuevas de Terceros/Migraciones/Sincronización central. Verificado disjunto de los PR abiertos (sin coincidencias en `gh pr diff --name-only`).
- **Ampliación de reserva de IT-834 (coordinador refac4, 2026-12-23):** `refaccionarias-platform/src/backend/Modulos/Terceros/LEEME.md` (solo la línea del aplicador). `Terceros.Contratos/DeclaracionTerceros.cs` (aviso al administrador central) NO se amplía: va en T7 (portal). La captura local con RFC repetido responde 409 `ter.tercero.identificador_fiscal_repetido` (el criterio de IT-834 que decía 422 se corrige a 409).
- **Ampliación de reserva de IT-831 (coordinador refac4, 2026-12-23, R-004 al VPS, DEC-265):** `refaccionarias-platform/src/backend/Pruebas/Integracion/Ventas/EscenarioVentas.cs` (fake `FoliosConFalla`, usado también por `Caja/EscenarioCobro.cs`) y `.../Taller/EscenarioTaller.cs` (fake `FoliosContados`): solo agregar el método nuevo delegando al `real` (una línea por fake). Ningún PR abierto los toca.
- **Reserva de IT-835 (VPS) (coordinador refac4, 2026-12-23; DEC-304, ficha R4 de la propuesta D9):** `iter/IT-835-ven-eventos-con-filas`: `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Aplicacion/Sincronizacion/AplicadorDeVentas.cs`, `.../EventosConFilasDeVentas.cs` (nuevo), `Modulos/Ventas/Ventas.Api/VentasModulo.cs` (solo el registro del decorador; el PR 656 del mismo programador también lo toca: rebasar tras fusionarlo), `Pruebas/Integracion/Ventas/EventosDeVentasConFilasPruebas.cs` (nuevo). Disjunta de IT-829 (`Documentos.cs`, `RutasDeVentas.cs`).
- **Reserva de IT-836 (local, programador-1) (coordinador refac4, 2026-12-23; DEC-306, ficha B5a):** `iter/IT-836-conciliar-base`: `refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/ConciliacionDiaria.cs`, `Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs` (solo registrar el comando), `Anfitrion.Sucursal/Comandos/ConciliarBase.cs` (nuevo), `Pruebas/Integracion/Sincronizacion/ConciliarBasePruebas.cs` (nuevo), `Modulos/Sincronizacion/LEEME.md` (una línea).
- **Ampliaciones de reserva para OpenCode (coordinador refac4, 2026-12-23, DEC-265, respuestas R-001 a R-003 en `para-opencode.md`):**
  - **IT-826:** solo la siembra de datos (ter_tercero, cat_concepto, ven_regla_descuento) en pruebas de integración EXISTENTES de `Pruebas/Integracion/Ventas/` y `Pruebas/Integracion/Sincronizacion/Central/`, y solo los archivos que la llave foránea rompa de verdad (los lista en su ficha). Excluidos por estar reservados a otros: `Ventas/EscenarioVentas.cs` e `Integracion/Taller/EscenarioTaller.cs` (IT-831), `Ventas/EventosDeVentasConFilasPruebas.cs` (IT-835), `Ventas/ContratoYVolumenDeVentasPruebas.cs` y `Ventas/ListaDeDocumentosConUnidadPruebas.cs` (IT-829), `Sincronizacion/ConciliarBasePruebas.cs` (IT-836) y los de `Sincronizacion/Central/` de los PR 667, 669, 672 y 677; si necesita uno de esos, se detiene y avisa.
  - **IT-833:** `backend/Modulos/Caja/Caja.Aplicacion/Cortes.cs`, `Turnos.cs`, `Cajas.cs`, `Movimientos.cs`, `RegistroDePagos.cs`, `Reembolsos.cs`: solo para publicar los eventos `pos.*` con `filas` (mismo patrón que IT-832). NO se amplía a `Abonos.cs`, `Anticipos.cs`, `VentasEnEspera.cs`, `Caja.Contratos/DeclaracionCaja.cs` ni `ModulosDeNegocioPruebas.cs`: un evento nuevo es cambio de especificación.
  - **IT-832:** `backend/Pruebas/Integracion/Catalogo/SincronizacionDePrecioDeSucursalPruebas.cs`, `AplicacionDeCatalogoEnElCentralPruebas.cs` y, si también se rompe, `SincronizacionDeCatalogoPruebas.cs`: solo los casos que alteran el cuerpo del evento y esperan `Falta`/`OtraEmpresa`/`Error`, y la l.147 (creado_por).
- **Reservas de IT-838 (VPS) e IT-839 (OpenCode), solo documentación (coordinador refac4, 2026-12-23, DEC-265):** IT-838 (`iter/IT-838-enmiendas-dec-300`): `refaccionarias-platform/docs/08-specifications/inventarios/SPEC-INV-003-traspasos-existencia-red.md`, `.../administracion/SPEC-SYN-002-sincronizacion-sucursal-central.md` (solo al final), `.../finanzas/SPEC-FIN-001-credito-abonos.md`, `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md`. IT-839 (`iter/IT-839-docs-estado-y-core`): `refaccionarias-platform/docs/08-specifications/core/SPEC-CORE-001-organizacion-acceso.md` (solo al final), `docs/estado-por-modulo.md`, `docs/pendientes-por-construir.md`. Excluido: `SPEC-INV-002` (PR 663).
- **Reserva de la herramienta de la fase 0 (coordinador refac4, 2026-12-23; DEC-314):** carpeta nueva `docs/herramientas/fase0-equipo/` (servidor de prueba, guiones de Windows, guía y tabla de resultados). Rama `docs/fase0-equipo`. Sin llaves, certificados ni datos reales.
- **Reserva de IT-848 (VPS) (coordinador refac4, 2026-12-23; DEC-314/315):** `iter/IT-848-renovacion-del-certificado` (base `integra/autorizacion-fase1`): bajo `refaccionarias-platform/instalador/`: `windows/renovar-certificado.ps1` y `linux/renovar-certificado.sh` (nuevos), `windows/instalar.ps1`, `linux/instalar.sh`, `windows/lib/comun.ps1`, `linux/lib/comun.sh` (solo agregar), `windows/desinstalar.ps1`, `linux/desinstalar.sh`, `comun/empaquetar.sh` (solo l.86 y l.91), `LEEME.md` (sección l.162-181), `pruebas/probar-windows.ps1` y `pruebas/probar-linux.sh` (solo agregar) y la ficha. Detalle exacto en la ficha.
- **Reserva de IT-870 (claude duet) (coordinador refac4, 2026-12-24; PR 693 fusionado):** rama `diseno/15-todos-estado` (base `main`): los archivos de «Archivos reservados» de `docs/iteraciones/IT-870.md` (pantallas de Aplicaciones, Referencias cruzadas, Tareas, Cotizaciones/Por seguir, Reservas, Negativos, Unidades y Conceptos con sus spec; tipos de `bibliotecas/nucleo`; `herramientas/recorrido/rediseno.mjs` en `TODOS_PIDE_SERVIDOR` y `CONTROLES`; `Conceptos.cs`; `ConceptosPruebas.cs` y `ReferenciasYVinculosPruebas.cs`) y la ficha.
- **Reserva de IT-872 (claude duet) (coordinador refac4, 2026-12-24):** rama `correccion/taller-surtido-recepcion-entrega` (base `main`): `refaccionarias-platform/src/frontend/aplicacion/src/app/taller/` `surtido.ts`, `recepcion.ts`, `orden-ficha.ts` y sus `.spec.ts`, y la ficha. No `taller/teclado.spec.ts` (PR 668).
- **Reserva de IT-871 (claude duet) (coordinador refac4, 2026-12-24; PR 700 y 701 fusionados):** rama `diseno/16-columnas-sin-cortes` (base `main`): los archivos de «Archivos reservados» de `docs/iteraciones/IT-871.md` (`bibliotecas/ui/tabla/*` y `herramientas/recorrido/navegador/rediseno.mjs` y, al quedar libre, `herramientas/recorrido/rediseno.mjs`). Disjunta de IT-837, que se lanza después con el programador local.
- **Ampliación de reserva de IT-871 (claude duet) (coordinador refac4, 2026-12-24; Q-007):** `herramientas/recorrido/rediseno.mjs` (solo el bucle de tablas, tarea 5) e `inventarios/existencias.ts` (solo `minimo: 3` en la columna «Existencia»), bajo `refaccionarias-platform/src/frontend/aplicacion/src/app/` para este último. Ningún PR abierto toca esos archivos.
- **Reservas de IT-873, IT-874 e IT-875 (claude duet) (coordinador refac4, 2026-12-24):** IT-873: ninguna de producto. IT-874 (`correccion/recorrido-filas-estables`, tras fusionar el 703): `herramientas/recorrido/navegador/rediseno.mjs` (solo `elegir`). IT-875 (`docs/guion-rediseno`): `docs/guion-aceptacion-ortega-2026-12-23.md` (solo la sección D).
- **Ampliaciones de reserva (VPS) (coordinador refac4, 2026-12-24; respuestas a Q-003 y Q-004):** IT-831: `Pruebas/Integracion/Ventas/EscenarioVentas.cs` (solo `FoliosConFalla`) y `Pruebas/Integracion/Taller/EscenarioTaller.cs` (solo `FoliosContados`), una línea cada uno, delegando `AvanzarHastaAsync` al real. IT-825: `Sincronizacion.Api/AlcanceDePcsDelPortal.cs` (solo la condición de `syn.enlace.no_activo` como 409).
- **Reserva de IT-877 (programador local) (coordinador refac4, 2026-12-24):** rama `correccion/desinstalar-proxy-del-runner` (base `main`): `refaccionarias-platform/instalador/central/desinstalar.sh` (solo `puerto_en_uso`) y la ficha. Ningún PR abierto toca ese archivo.
- **Reservas de IT-850, IT-851, IT-852 e IT-853 (coordinador refac4, 2026-12-24; DEC-314/315; `integra/autorizacion-fase1` ya actualizada con `main`):** los archivos de la sección «Reserva» de cada ficha (`docs/iteraciones/IT-850.md` a `IT-853.md`). IT-850 e IT-851 (pantallas, claude duet, diseño del prototipo y tokens comunes), IT-852 (VPS; parte B espera el PR 669), IT-853 (documentación; parte inicial a Haiku local, el resto tras las fusiones indicadas en la ficha).
- **Reservas de IT-878 a IT-881 (coordinador refac4, 2026-12-24; DEC-317):** IT-878 (local, Opus, `diseno/18-margen-inicial`): los archivos de la sección «Archivos reservados» de su ficha. IT-879 (local, Haiku, `docs/sync-al-dia-fase1`, base integra): SPEC-SYN-001 y SPEC-SYN-005 (solo §7) y `Modulos/Sincronizacion/LEEME.md`; espera PR 707 y 704. IT-880 (OpenCode): solo su ficha y una sección de `fase0-equipo/RESULTADOS.md`; espera 711, 699, 704. IT-881 (duet): la ficha; reserva de pantallas se amplía tras IT-878. Ampliada (Q-012, coordinador, 2026-12-25): `ventas/turno-actual.ts`, `ventas/turno-actual.spec.ts`, `ventas/caja-diseno.css`.
- **Reserva de IT-882 (local, Opus) (coordinador refac4, 2026-12-24):** los archivos de la sección «Archivos reservados» de su ficha (`bibliotecas/ui/iconos/`, `boton/`, `campo/`) y, ampliada el 2026-12-24 por el coordinador, `bibliotecas/ui/aviso/aviso.ts`, `aviso.html`, `bibliotecas/ui/LEEME.md` y la regla de selectores de `eslint.config.mjs` (solo la excepción por atributo). PR 714 ya fusionado; va antes de IT-881.
- **Nota IT-878:** el paso 2 (`loadChildren` de ventas) NO se hace: obligaría a tocar `ter-cat/seccion-principales.spec.ts` y gana 2–4 kB; se decide con la medición del PR 714.
- **Reserva de IT-883 (local, Haiku) (coordinador refac4, 2026-12-24):** `docs/propuestas/medicion-ci-github-2026-12-24.md` y su ficha; solo lectura.
- **Reservas de IT-854 a IT-856, IT-858 a IT-861 (coordinador refac4, 2026-12-24; fases 2 y 3 y Mac, DEC-314/315/316):** los archivos de la sección «Archivos reservados» de cada ficha. Todas en cola y **NO lanzar** hasta cumplir la puerta de su ficha (resultados de iPhone/Android; IT-857 fusionada; IT-860: cero equipos del método anterior y aprobación de Ortega; IT-859: confirmar ADR-015). IT-861 puede lanzarse al integrarse la fase 1.
- **Reservas de IT-883 a IT-886 (coordinador refac4, 2026-12-24; CI de GitHub, aprobado por Ortega):** IT-883: `docs/propuestas/medicion-ci-github-2026-12-24.md`. IT-884: `.github/workflows/*.yml` (solo pasos de caché). IT-885: `docs/herramientas/grupos-ci.py` y selección en `backend.yml`. IT-886: `.github/workflows/instalador-central.yml`. Orden: 884, 885, 886 (comparten workflows); PR hacia `main`.
- **Reserva de IT-887 (local, Opus) (coordinador refac4, 2026-12-24; cambio B de la CI, aprobado por Ortega):** `.github/workflows/instalador.yml`, `.github/workflows/instalador-central.yml` y su ficha. Orden de CI: 884, 885, 887, 886.
- **Ampliación de reserva de IT-851 (coordinador refac4, 2026-12-24; Q-009 de duet):** `dispositivos-edicion.servicio.ts` (nuevo, junto a `dispositivos.servicio.ts`) solo para `editar` y `anularCodigo`.
- **Reserva de IT-888 (claude duet) (coordinador refac4, 2026-12-24; DEC-320):** la ficha y lo que liste su paso 0; se amplía antes de editar. Va después de IT-850, IT-851 e IT-881. Ampliada (Q-013, coordinador, 2026-12-25): `docs/guion-aceptacion-ortega-2026-12-23.md` (sección D); `crm/cotizaciones.ts` y su spec; `herramientas/recorrido/rediseno.mjs` y `guion-filtros.prueba.mjs`; `backend/Modulos/Crm/Crm.Aplicacion/Seguimiento.cs`, `Crm.Api/RutasDeCrm.cs` y `Pruebas/Integracion/Crm/SeguimientoPruebas.cs`; `taller/estilos.css`; `compras/compra-detalle.ts`; `cascaron/cascaron.html`, `cascaron.ts`, `cascaron-diseno.css`, `cascaron.spec.ts`, `estatus-de-barra.ts` (nuevo), `indicador-respaldo.ts`, `instalacion/aviso-instalacion.ts` y `herramientas/prueba-a-fondo-cabecera-y-riel.prueba.mjs`; `ventas/venta-mostrador.ts`, `venta-mostrador-diseno.spec.ts` y `ventas/LEEME.md`.
- **Ampliación de reserva de IT-832 (coordinador refac4, 2026-12-24, DEC-265):** `Pruebas/Integracion/Catalogo/RevisionDeAltasUrgentesPruebas.cs`, solo el helper `AplicarEnCentralAsync` (sin relajar aserciones). **IT-839:** `docs/05-data-model/modelo-fisico.md` línea ~204, solo alinear la purga de sesiones con DEC-292.
- **Ampliación de reserva de IT-852 (coordinador refac4, 2026-12-24, DEC-265; Q-013):** `Pruebas/Integracion/Central/AltaDePcDesdeElPortalPruebas.cs`, solo actualizar IT712_2a (y la línea ~304 si aplica) a la semántica nueva de IT-852, sin relajar aserciones.
- **Reservas IT-892, IT-893, IT-894 (coordinador refac4, 2026-12-25):** IT-892 solo su ficha (duet); IT-893 `inicio-sesion.ts`, `equipo-servicio.ts`, interceptor y sus specs (duet, tras IT-843/844); IT-894 `docs/aceptacion/guion-autorizacion-fase1.md` e `IT-880.md` parte B (OpenCode).
- **Reserva de IT-896 (local, Sonnet) (coordinador refac4, 2026-12-25):** `docs/herramientas/semaforo-local.sh`, `probar-semaforo-local.sh` y su ficha; espera la fusión del PR 732 (IT-891).
- **Ampliación de reserva de IT-851 (coordinador refac4, 2026-12-25, DEC-265):** `nucleo/dispositivo/dispositivos-edicion.servicio.ts` y su `.spec.ts` (archivos nuevos, sin choque; separados de `dispositivos.servicio.ts` para no crecer el paquete inicial, DEC-317).
- **Reservas de IT-900 a IT-904 e IT-833b (coordinador refac4, 2026-12-25 noche, DEC-265):** IT-900 (VPS): los archivos de cada PR de la cola antigua (656, 661, 666 a 669, 671 a 674, 677, 679, 684, 685, 690), sin ampliar. IT-901 y IT-903: solo lectura, sin archivos. IT-902 (local, Sonnet): `docs/iteraciones/IT-902.md`. IT-904 (local, Haiku): línea Estado de `docs/iteraciones/IT-8*.md` y reservas cerradas de `docs/estado.md`. IT-833b (VPS): excepción del tope de filas en `Modulos/Caja`, su prueba en `Pruebas/Integracion/Caja/` y el LEEME de POS.
- **Ampliación de reserva de IT-876b (coordinador refac4, 2026-12-25 noche, ciclo 1 de Opus sobre el PR 748):** se añade `Pruebas/Integracion/Inventarios/EsquemaRedPruebas.cs` (la prueba AC_INV_14_1 debe aceptar migraciones posteriores a la 0006) y el filtro por `empresa_id` y `sucursal_id` en `EsperadasAsync` de `LotesDeInventarios.cs`. Criterio 3 (filtro en `LineaBaseDeInventarios.ExportarAsync`) queda para R6–R8, aceptado.
- **Ampliación de reserva de IT-893 (coordinador refac4, 2026-12-25 noche, revisión Sonnet PASA del PR 740):** `src/frontend/.../sesion.servicio.ts` (donde vive `esRutaDeDispositivo`) y su interceptor `sesion.interceptor.ts`, solo para lo que ya contiene el diff.
- **Reserva de IT-905 (duet, coordinador refac4, 2026-12-25 noche):** `src/frontend/herramientas/recorrido/**`, pruebas de pantalla que fallen (con aviso previo) y `docs/iteraciones/IT-905.md`.
- **Reserva de IT-892 (duet, aprobada por Ortega 2026-12-25; coordinador refac4):** rama desde main; prefijo `refaccionarias-platform/`: `src/backend/Modulos/Reportes/Reportes.Contratos/DeclaracionReportes.cs`, `Reportes.Aplicacion/ConsultarExportaciones.cs`, `Reportes.Aplicacion/Exportaciones.cs`, `Reportes.Api/RutasDeReportes.cs`, `src/backend/Pruebas/Integracion/Reportes/ExportacionesDeLaEmpresaPruebas.cs` (nuevo), `src/frontend/aplicacion/src/app/administracion/exportaciones/**` (nuevo), `administracion/administracion.ts`, `administracion/compartido/permisos.ts`, `app.routes.ts` (una ruta), `docs/02-requirements/permisos.md`, `docs/08-specifications/administracion/SPEC-REP-001-reportes-operativos.md` (§6.1) y `docs/iteraciones/IT-892.md`. Sin `ReportesModulo.cs` ni `Reportes/LEEME.md` (del PR 656). `administracion.ts` y `permisos.ts` también los toca 717 (integra): el que entre segundo fusiona. Segunda revisión Opus (seguridad).
- **Reserva de IT-906 e IT-907 (VPS, coordinador refac4, 2026-12-25 noche):** IT-906 `Pruebas/Integracion/**/ImportacionesInterrumpidasPruebas.cs` y su ficha; IT-907 solo su ficha.
- **Reserva de IT-849b e IT-909 (coordinador refac4, 2026-12-25 noche):** rama `correccion/IT-849b-shell-matrix` (PR 752, base integra): `.github/workflows/instalador.yml` (solo el paso «Autorizar equipo»), `refaccionarias-platform/instalador/pruebas/probar-autorizar-equipo-windows.ps1` y `docs/iteraciones/IT-849.md` (anotación). La línea 121 de IT-849.md se confirma cuando la corrida 51895975618 termine en verde.
- **Ampliación de reserva IT-892 (coordinador refac4, 2026-12-26):** además de lo anterior, `src/backend/Pruebas/Arquitectura/Cuentas/CuentasDeReportes.cs` (contadores 8 rutas y 11 permisos) y `src/frontend/aplicacion/src/app/administracion/administracion.spec.ts` (lista de rutas hijas); cambios mecánicos aceptados tras la revisión Opus del PR 758.
- **Ampliación de reserva IT-834 (coordinador refac4, 2026-12-26; Q-017):** `src/backend/Pruebas/Arquitectura/Cuentas/CuentasDeTerceros.cs` (solo la línea de huella de la migración 0005) y las pruebas nuevas del caso del primero con versión nueva y la prueba cruzada de FIN y COM bajo `src/backend/Pruebas/Integracion/Terceros/`.
- **Reservas de IT-854, IT-855, IT-858, IT-861 e IT-911 a IT-915 (planificador, 2026-12-26, DEC-265 y orden de Ortega de máxima capacidad):** las de cada ficha (`docs/iteraciones/IT-nnn.md`, «Archivos reservados»). Orden de choques: la migración de `syn` la tiene una sola a la vez (IT-854 primero; IT-861 parte B después); `CambiosYOrdenesEnElCentral.cs` y `CambiosYOrdenesEnLaSucursal.cs` son de los PR 716 y 669 y luego de IT-858; `Core.Contratos/Sincronizacion.cs`, `Sincronizacion.Infraestructura/Registro.cs` y `ComandosDelServidor.cs` son de IT-912 hasta fusionar; IT-913 e IT-914 reservan los restauradores y el registro de sus módulos y esperan a IT-912 (IT-914 también a los PR 685, 748 y 677); IT-915 reserva solo archivos nuevos de `bibliotecas/portal/` más `portal.rutas.ts`, `portal.mensajes.ts`, `index.ts`, `marco-del-portal.ts` y `mis-sesiones.ts`; IT-911 solo guiones del semáforo y fichas. Ninguna toca archivos de los PR abiertos al 2026-12-26.
- **Ampliación de reserva de IT-915 (coordinador, 2026-12-26; por la revisión Sonnet de la PR 763):** `refaccionarias-platform/src/frontend/bibliotecas/portal/src/portal.config.spec.ts`, solo la lista de rutas hijas (agregar `invitaciones` y `factores`), sin relajar aserciones.
- **Ampliaciones de reserva (coordinador, 2026-12-26, DEC-265; respuestas a Q-018 y Q-019 del VPS):** (1) **IT-854** (Q-018) suma, sin relajar aserciones: `Sincronizacion.Dominio/Dispositivo.cs` (`AutorizarConHuella` admite `Archivo` solo si el tipo es `movil` o `tableta`; en una PC sigue rechazado), `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs`, `Pruebas/Integracion/Anfitrion/CoberturaDeSeguridadDeRutasPruebas.cs`, `Pruebas/Integracion/Core/CanalDePeticionesPruebas.cs`, `Pruebas/Integracion/Sincronizacion/EsquemaSincronizacionPruebas.cs` y `EsquemaHuellaDelEquipoPruebas.cs`. (2) **IT-805** (Q-019): `Pruebas/Integracion/Core/PortalAlcancePruebas.cs`, solo los 4 casos de `/yo/factores`. (3) **IT-855**: `bibliotecas/nucleo/dispositivo/almacen-identidad.ts` y `dispositivos.tipos.ts` (ofrecer `movil` y `tableta`). IT-917 e IT-918: sus fichas.
- **Reasignaciones (coordinador, 2026-12-26, orden de Ortega «adelanta las partes B de IT-861 e IT-858»):** **IT-858** pasa del VPS a local (programador-1 Opus), base `integra/autorizacion-fase1`; reserva de su ficha; los archivos `CambiosYOrdenes*` solo tras entrar 716 y 669. **IT-861 parte B**: local (programador-1 Opus), apilada sobre `iter/IT-854-activacion-movil`; migración `syn/0030` (la 0029 es de IT-854) y la validación de `proteccion` en el servidor (solo `enclave` nuevo); si necesita un archivo fuera de la reserva de su ficha, se detiene y avisa. El VPS ya no lleva IT-858.
- **Reservas de IT-919 a IT-924 (planificador, 2026-12-26; orden de máxima capacidad):** las de cada ficha, todas con archivos nuevos o sin choque con PR abiertos: IT-919 `aplicacion/src/app/ventas/teclado.spec.ts`; IT-920 `Pruebas/Unitarias/Core/MarcaDelPortalPruebas.cs`; IT-921 `docs/herramientas/con-mysql-pruebas.sh`, `mysql-pruebas.sh` y `probar-con-mysql-pruebas.sh` (nuevo); IT-922 `Pruebas/Integracion/Core/PortalFormaDeRespuestaPruebas.cs` (tras 661 e IT-805); IT-923 `.github/workflows/instalador.yml`, `instalador/comun/empaquetar.sh`, `instalador/pruebas/probar-modos-empaquetar-secretos.sh` y `docs/guias/autorizar-equipos.md` (tras 765, base integra); IT-924 `instalador/mac/autorizar-equipo.sh`, `instalador/pruebas/probar-autorizar-equipo-mac.sh` y `docs/guias/autorizar-equipo-mac.md` (tras 765). IT-923 e IT-924 son disjuntas entre sí; IT-922 no toca los archivos de IT-804, IT-805 ni IT-917.

- **Reservas de IT-950 a IT-957 (planificador, 2026-12-26; fichas escritas, sin lanzar):** IT-950 `aplicacion/src/app/reportes/teclado.spec.ts` y `avisos/teclado.spec.ts` (nuevos); IT-951 `aplicacion/src/app/administracion/teclado.spec.ts` (nuevo); IT-952 `Pruebas/Integracion/Finanzas/VolumenDePorPagarPruebas.cs` (nuevo); IT-953 `docs/aceptacion/guion-demo-e2.md`; IT-954 `docs/aceptacion/AUDITORIA-dinero-main-2026-12-26.md` (tras 666, 671, 685, 690); IT-955 `docs/aceptacion/AUDITORIA-inventario-main-2026-12-26.md`; IT-956 `refaccionarias-platform/docs/04-architecture/catalogo-api.md`; IT-957 `docs/propuestas/enmienda-spec-aut-001-unidades-pesadas.md`. Ninguna toca archivos de PR abiertos ni de IT-854, 855, 858, 861, 912 a 924. Se registran al lanzar cada una.
- **Reservas de IT-930 a IT-937 (planificador, 2026-12-26; tercera tanda):** las de cada ficha, todas con archivos nuevos: IT-930 `docs/herramientas/puertas-instalador.sh` y `docs/herramientas/pruebas/probar-puertas-instalador.sh`; IT-931 `instalador/pruebas/{humo-posinstalacion.sh,humo-posinstalacion.ps1,probar-humo-linux.sh,probar-humo-windows.ps1}` y `docs/guias/lista-verificacion-post-instalacion.md`; IT-932 `instalador/pruebas/probar-actualizar-desde-anterior-linux.sh` y `docs/guias/actualizar-sucursal.md`; IT-933 `docs/aceptacion/guion-ortega-primera-entrega.md`; IT-934 `docs/herramientas/medir-tls-huella.sh` y `docs/aceptacion/medicion-arranque-tls-huella.md`; IT-935 `refaccionarias-platform/docs/00-governance/cambios/SC-037.md`; IT-936 `docs/herramientas/contar-equipos-metodo-anterior.sh`, `docs/herramientas/pruebas/probar-contar-equipos.sh`, `docs/guias/migrar-equipos-al-metodo-nuevo.md` y `docs/aceptacion/acta-retiro-metodo-anterior.md`; IT-937 `docs/aceptacion/confirmaciones-fase2-dispositivos.md` y una remisión en `docs/herramientas/fase0-equipo/RESULTADOS.md`. Sin choque con PR abiertos (cotejado con `gh pr list --json files`).
- **Reserva de IT-958 (coordinador, 2026-12-26):** `aplicacion/src/app/ventas/turno-dialogos.ts` y `.spec.ts`, y la prueba del corte de `ventas/teclado.spec.ts` (de IT-919, PR 779: el 958 arranca al fusionarse).
- **Ampliación de reserva de IT-861 B (coordinador, 2026-12-26):** `Sincronizacion.Dominio/HuellaDeEquipo.cs`, `Sincronizacion.Dominio/Dispositivo.cs`, `Sincronizacion.Aplicacion/ActivacionDeEquipo.cs`, `Sincronizacion.Infraestructura/Mapeo/Mapeos.cs`, `AutorizarDeNuevoDispositivoPruebas.cs`, `ActivacionDeEquipoPruebas.cs` y `EsquemaProteccionEnclavePruebas.cs` (nuevo). `EsquemaHuellaDelEquipoPruebas.cs` sigue siendo de IT-854 (VPS).

- **Reservas de IT-960 a IT-968 (planificador, 2026-12-26; cuarta tanda; fichas escritas, sin lanzar):** IT-960 `Inventarios.Aplicacion/ContratosEnProceso.cs` y `Pruebas/Integracion/Inventarios/CompensacionPorParDeTiposPruebas.cs`; IT-961 `Inventarios.Aplicacion/Sincronizacion/AplicadorDeInventarios.cs` (solo tras fusionar el PR 748) y `AplicadorDeInventariosAlcancePruebas.cs`; IT-962 `Sincronizacion.Api/RutasDelEnlace.cs`, `RutasDeEmergenciaCentral.cs` e `IdempotenciaDelEnlaceYEmergenciaPruebas.cs`; IT-963 `aplicacion/src/app/ventas/devolucion-panel.spec.ts`, `cancelar-devolver.spec.ts`, `anticipos-en-paneles.spec.ts` y `credito/abonos.spec.ts`; IT-964 `ventas/teclado-cobro.spec.ts`; IT-965 `Pruebas/Integracion/Reportes/VolumenDeReportesDeV1Pruebas.cs`; IT-966 `inicio-sesion/`, `cambio-contrasena/` y `activar-pc/` `teclado.spec.ts` (nuevos); IT-967 `docs/aceptacion/AUDITORIA-crm-rep-tal-main-2026-12-26.md`; IT-968 `Ventas.Aplicacion/CalcularPrecios.cs`, `DocumentosPorOrigen.cs`, contrato de INV y `ContratosEnProceso.cs` (tras IT-960, IT-914 y los PR 685, 690 y 748). Ninguna toca archivos de PR abiertos ni de IT-854, 855, 858, 861, 912 a 924, 950 a 958. Se registran al lanzar cada una.
- **Ampliación de reserva de IT-960 (coordinador, 2026-12-26):** `Pruebas/Integracion/Inventarios/PropiedadDelLibroPruebas.cs` y `EventosCompletosPruebas.cs` (solo cambiar el par de compensación a uno real).

- **Reserva de IT-1000 (coordinador, 2026-12-26; ficha escrita, sin lanzar; tras fusionar el PR 768):** `src/frontend/bibliotecas/nucleo/dispositivo/dispositivos.tipos.ts` y `dispositivos.servicio.spec.ts`. Se registra al lanzar.
- **Reservas de IT-970 a IT-977 (planificador, 2026-12-26; quinta tanda; fichas escritas, sin lanzar):** IT-970 `Taller.Aplicacion/{AsignarOrden,EditarOrden,AlcanceDelTecnico,SurtirRefacciones.Reingreso,DocumentosPorSeguirDeTaller}.cs` y `Pruebas/Integracion/Taller/AlcanceEnConsultasHijoPruebas.cs`; IT-971 `Pruebas/Integracion/Reportes/ProcesadorSinCruzarEmpresasPruebas.cs` (parte B: `Reportes.Aplicacion/Exportaciones.cs` y `ProcesarExportaciones.cs`, solo tras fusionar el PR 766); IT-972 `Pruebas/Arquitectura/FronterasDeCrmPruebas.cs`; IT-973 (tras PR 782) `bibliotecas/ui/campo/*`, `inicio-sesion/` y `cambio-contrasena/` (`.html`, `.ts`) y los tres `teclado.spec.ts` de IT-966; IT-974 (tras PR 788) `reportes/exportaciones-panel.{ts,spec.ts}` y la marca en `reportes/teclado.spec.ts`; IT-975 (tras PR 787) `ventas/teclado.spec.ts`; IT-976 `docs/aceptacion/MUTACIONES-inventario-2026-12-26.md`; IT-977 `docs/aceptacion/MUTACIONES-crm-rep-tal-2026-12-26.md`. Ninguna toca archivos de PR abiertos ni de IT-854, 855, 858, 861, 912 a 924, 950 a 968. Se registran al lanzar cada una.

- **Reservas de IT-980 a IT-985 (planificador, 2026-12-26; sexta tanda; fichas escritas, sin lanzar):** IT-980 `aplicacion/src/app/ventas/devolucion-panel-resolucion.spec.ts`; IT-981 `aplicacion/src/app/administracion/licencia/licencia.ts`, `licencia/licencia.spec.ts` y `administracion/teclado.spec.ts`; IT-982 `refaccionarias-platform/docs/04-architecture/catalogo-api.md`; IT-983 `docs/aceptacion/COTEJO-permisos-2026-12-26.md`; IT-984 `docs/pendientes-por-construir.md` y `docs/estado-por-modulo.md`; IT-985 `docs/aceptacion/COBERTURA-CP-2026-12-26.md`. Disjuntas entre sí y con los PR abiertos.

- **Reservas de IT-986 a IT-993 (planificador, 2026-12-26; séptima tanda; fichas escritas, sin lanzar):** IT-986 `Pruebas/Integracion/Terceros/RolesDeTerceroPruebas.cs`; IT-987 `Pruebas/Integracion/Taller/PresupuestoBorradorPruebas.cs`; IT-988 `aplicacion/src/app/taller/recepcion.spec.ts`; IT-989 `Pruebas/Integracion/Automotriz/NavegacionYUnidadPruebas.cs`; IT-990 `docs/aceptacion/COTEJO-rutas-tal-2026-12-26.md`; IT-991 `docs/02-requirements/permisos.md` (tras PR 803); IT-992 `docs/09-testing/matriz-trazabilidad.md` y una línea de SPEC-AUT-001 (tras PR 796); IT-993 ninguna (NO lanzar: decisión de Ortega). Disjuntas de los PR abiertos al 2026-12-26 (677 y 798 tocan otros archivos de TER y TAL). Se registran al lanzar cada una. IT-980: quitada la M3 equivalente.
- **Ampliación de reserva de IT-988 (coordinador, 2026-12-26):** `aplicacion/src/app/taller/recepcion.ts` (una línea: tras el alta de unidad en `nuevaUnidad()` seleccionar la unidad devuelta con `elegirUnidad`; el caso `it.fails` de `recepcion.spec.ts` pasa a `it`).

- **Reservas de IT-994 a IT-999 (planificador, 2026-12-26; octava tanda; fichas escritas, sin lanzar):** IT-994 `Pruebas/Integracion/Terceros/DuplicadosDeUnTerceroPruebas.cs` (nuevo); IT-995 `Pruebas/Integracion/Caja/VentaEnEsperaAlcancePruebas.cs` (nuevo); IT-996 `aplicacion/src/app/modulo-no-admitido/modulo-no-admitido.spec.ts` (nuevo) y `aplicacion/src/app/pantalla-pendiente/pantalla-pendiente.spec.ts`; IT-997 `docs/04-architecture/catalogo-api.md` (NO lanzar hasta fusionar el PR 809); IT-998 `docs/aceptacion/COBERTURA-PS-01-29-2026-12-26.md`; IT-999 `docs/aceptacion/COBERTURA-PS-30-56-2026-12-26.md`. Disjuntas de los PR abiertos al 2026-12-26 (el 807 toca otro archivo de TER; el 769 otros de Caja; el 799 otras carpetas de pantallas). Se registran al lanzar cada una.
- **Reservas de IT-1001 a IT-1006 (planificador, 2026-12-26; novena tanda; fichas escritas, sin lanzar):** IT-1001 `Pruebas/Integracion/Transversales/CargasDeArchivosHostilesPruebas.cs` (nuevo); IT-1002 `Pruebas/Integracion/Taller/AccesoDirectoAlArchivoDeOrdenPruebas.cs` (nuevo; parte B bloqueada por D-1); IT-1003 `Pruebas/Integracion/Datos/AutorizacionDelClienteSoloInsercionPruebas.cs` y `Pruebas/Arquitectura/AutorizacionDelClienteDeclaracionPruebas.cs` (nuevos); IT-1004 `Pruebas/Integracion/Caja/VentaYCobroConIdentificadoresAjenosPruebas.cs` (nuevo; el PR 690 toca otros archivos de Caja y Ventas); IT-1005 `Pruebas/Integracion/Transversales/EmpresaYSucursalEnElCuerpoPruebas.cs` (nuevo); IT-1006 `docs/aceptacion/COBERTURA-RUTAS-ID-TAL-AUT-2026-12-26.md` (nuevo). Disjuntas de los PR abiertos al 2026-12-26 y entre sí. Se registran al lanzar cada una.
- **Reservas de IT-1007 a IT-1011 (planificador, 2026-12-26; décima tanda; fichas escritas, sin lanzar):** IT-1007 `Pruebas/Integracion/Taller/OrdenAjenaEnRutasDeDineroYCierrePruebas.cs`; IT-1008 `Pruebas/Integracion/Taller/OrdenAjenaEnPresupuestoYLineasPruebas.cs`; IT-1009 `Pruebas/Integracion/Taller/OrdenAjenaEnSurtidoDeRefaccionesPruebas.cs`; IT-1010 `Pruebas/Integracion/Automotriz/RecursosDeOtraEmpresaEnReferenciasYVehiculoPruebas.cs`; IT-1011 `Pruebas/Integracion/Taller/OrdenDeOtraEmpresaEnRutasDeDineroPruebas.cs` (todos nuevos). Disjuntas de los PR abiertos al 2026-12-26 (PR 798/IT-970 toca `Taller.Aplicacion/*` y `AlcanceEnConsultasHijoPruebas.cs`) y entre sí. Se registran al lanzar cada una.

- **Ampliaciones de reserva (coordinador, 2026-12-27, respuestas a latidos):** IT-835 (PR 685) `Pruebas/Integracion/Ventas/AplicacionDeVentasEnElCentralPruebas.cs` (helper `Con`) y `PrecioDeSucursalEnLaVentaPruebas.cs` (helper `SinOrigen`), solo quitar `filas` del cuerpo al simular un evento viejo o inválido; IT-805 (PR 778) `Modulos/Core/Core.Contratos/TablasDeCore.cs` (una línea: `Borrar` en `core_segundo_factor`); IT-873 (duet) corrección `aplicacion/src/app/administracion/exportaciones/exportaciones.ts` y `exportaciones.spec.ts` (atributo `data-consultar` del botón).

- **Reasignación de IT-1009 (coordinador, 2026-12-27, DEC-328):** de `lab-refax` a `win-claude` (aprobada por Ortega); misma reserva (`Pruebas/Integracion/Taller/OrdenAjenaEnSurtidoDeRefaccionesPruebas.cs`); se activa con el primer latido de `win-claude`.
- **Reserva de IT-1015 (coordinador, 2026-12-27; ficha escrita, sin lanzar; tras fusionar el PR 829):** `Pruebas/Integracion/Taller/OrdenAjenaEnCancelarLineaYEnviarPresupuestoPruebas.cs` (nuevo) y `docs/iteraciones/IT-1015.md`.
- **Reasignación de IT-1008 (coordinador, 2026-12-27, DEC-328):** de `lab-refax` a `win-claude`; misma reserva (`Pruebas/Integracion/Taller/OrdenAjenaEnPresupuestoYLineasPruebas.cs`). IT-1015 y IT-1012 quedan en la cola de `win-claude`/`lab-refax` (activación por canal tras fusionar los PR 829 y 798).
- **Reasignación de IT-994 (coordinador, 2026-12-27, DEC-328):** de `lab-refax` a `win-claude` (tercer agente); misma reserva (`Pruebas/Integracion/Terceros/DuplicadosDeUnTerceroPruebas.cs`, nuevo).

- **Reservas de IT-1040 a IT-1047 (planificador, 2026-12-27; fichas escritas, sin lanzar):** IT-1040 `Pruebas/Integracion/Terceros/VolumenDeBusquedaDeTercerosPruebas.cs`; IT-1041 `Pruebas/Integracion/Inventarios/VolumenDeConteosYTraspasosPruebas.cs`; IT-1042 `Pruebas/Integracion/Core/VolumenDeBitacoraYAutorizacionesPruebas.cs`; IT-1043 `Pruebas/Integracion/Transversales/CuerpoDistintoEnRutasDeDineroPruebas.cs`; IT-1044 `docs/aceptacion/MUTACIONES-dinero-2026-12-27.md`; IT-1045 `Pruebas/Integracion/Migraciones/MigracionesConDatosPreviosPruebas.cs`; IT-1046 `docs/aceptacion/COTEJO-rutas-dinero-2026-12-27.md`; IT-1047 `.github/workflows/volumen.yml` (tras fusionar IT-1040 a IT-1042). Todos nuevos salvo `volumen.yml`; disjuntos entre sí y de los PR abiertos al 2026-12-27 (`gh pr list --state open --json number,files`). Se registran al lanzar cada una.

- **Reservas de IT-1030 a IT-1036 (planificador, 2026-12-27; fichas escritas, sin lanzar; carril duet; todas con archivos nuevos o sin choque con PR abiertos):** IT-1030 `aplicacion/src/app/paleta/paleta-comandos.spec.ts` (nuevo); IT-1031 `aplicacion/src/app/reportes/rutas.spec.ts` (nuevo); IT-1032 `bibliotecas/nucleo/comun/codigos-de-error.spec.ts`, `bibliotecas/nucleo/administracion/core.mensajes.ts` y `bibliotecas/nucleo/catalogo/catalogo.mensajes.ts`; IT-1033 `bibliotecas/portal/pantallas/{auditoria,politica-de-precios,altas-urgentes,versiones,publicar-version}.ts` y `herramientas/portal-foco.prueba.mjs` (nuevo); IT-1034 `aplicacion/src/app/ventas/accesibilidad-caja.spec.ts` (nuevo); IT-1035 `herramientas/recorrido/{banderas-recorrido.mjs,banderas-recorrido.prueba.mjs,rediseno.mjs}` (tras cerrar IT-905, que tiene `recorrido/**`); IT-1036 `herramientas/recorrido/navegador/rediseno.mjs`, `rediseno-oscuro.prueba.mjs` (nuevo) y `rediseno.mjs` solo tras fusionar IT-1035. Prefijo `refaccionarias-platform/src/frontend/`. Sin choque con IT-916 (tokens y `valores-sueltos`), IT-855, la corrección de `data-consultar` (PR 831) ni el PR 763 (otras pantallas del portal).

- **Reservas de IT-1016 a IT-1023 (planificador, 2026-12-27; undécima tanda; fichas escritas, sin lanzar):** todas archivos nuevos bajo `Pruebas/Integracion/`: IT-1016 `Taller/OrdenAjenaEnEscriturasDeActividadesPruebas.cs`; IT-1017 `Taller/OrdenAjenaEnHallazgosYRetiroPruebas.cs`; IT-1018 `Taller/OrdenAjenaEnLecturasConImportesPruebas.cs`; IT-1019 `Taller/ListasYCamposDeOtraEmpresaPruebas.cs`; IT-1020 `Automotriz/LecturasDeOtraEmpresaEnPartesYFichaPruebas.cs`; IT-1021 `Transversales/CadenaDeTrazabilidadDeLaOperacionPruebas.cs`; IT-1022 `Taller/EntregaDeRefaccionNoAutorizadaPruebas.cs`; IT-1023 `Taller/CalidadConParametroDelEjecutorPruebas.cs`; más cada ficha `docs/iteraciones/IT-10nn.md`. IT-1016, 1017 y 1018 se activan tras fusionar el PR 829 (ayudante de empresa).
