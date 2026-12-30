# Cola de trabajo (flujo continuo, orden de Ortega del 2026-12-10)

**ACTIVA (Ortega, 2026-12-11: «lanza las tareas a maxima capacidad»).** En curso: IT-511 (PR 357) e IT-517 (PR 358) en CI; IT-518 (versión de CAT), IT-519 (TAL OC-11), IT-520 (catalogo-api.md). Siguiente: eventos de INV completos (SPEC-SYN-002 §7.3 y §13.3) y alta urgente (N2).

## Tope en la Mac de desarrollo (medido el 2026-12-12; sustituye al del servidor mientras se trabaje aquí)
Equipo: Apple M2, 8 núcleos, 16 GB (Docker: 8 CPU, 7.6 GB), arm64. Base con las aplicaciones de Ortega: carga ~3, swap ~5 GB.
- Medido: Release completo 46 s; unitarias 53 s; arquitectura 11 s; `PreciosPruebas` 59 s sola y 98 s acompañada.
- Con 2 integraciones y la batería de pantallas a la vez: carga 38, swap de 5 a 9 GB y el filtro `Ventas` no terminó en 560 s.
- **Tope:** hasta 3 agentes (1 programador de servidor, 1 ligero y 1 revisor) y **un solo trabajo pesado local a la vez**
  (compilar, probar o `ng`). Antes de lanzar: carga de 1 min ≤8, `memory_pressure` libre ≥30 % y swap sin crecer más de 1 GB.
  Las corridas anchas van a la CI. Sin `flock` ni `/opt/dotnet`: se usa `dotnet` del PATH.
- Sin sesión de GitHub en esta Mac: se trabaja en ramas locales; no se sube ni se fusiona hasta que Ortega la inicie.

En curso: IT-536 (TAL OC-17).

**Control de estatus cada hora (Ortega, 2026-12-12):** sin esperar a que se queden sin trabajo.

**Delegación de Ortega hasta el 2026-12-26 (DEC-265):** no esperar respuestas; aplicar la recomendación y registrarla.

**Fichas listas para asignar (2026-12-12):** IT-540 (descuento manual; al fusionar IT-536), IT-538 (OC-18a; al fusionar IT-536,
después de IT-540), IT-542 (línea base de VEN; tras IT-541, en curso), IT-539 (OC-18b; tras IT-538; dudas resueltas en DEC-266). Las tres reservan Taller: una tras otra.

**Regla:** al terminar un agente, el coordinador lanza de inmediato: (1) su revisor, si la ficha es compleja; (2) la primera ficha de esta cola cuya dependencia esté cumplida y cuya reserva no choque. Tope por medición: carga ≤6 y ≥2 GB disponibles; en la práctica, 2 programadores de servidor compilando más 1 o 2 ligeros (pantallas, guiones, documentos, revisión). Mantener al menos 3 fichas listas: al lanzar una, escribir la siguiente.

| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| — | IT-510 filtro «Hasta» en pendientes de cobro | servidor | — | en curso |
| — | IT-511 escritura cerrada (CORE y CAT) | servidor | — | en curso |
| — | IT-516 clave de versiones en el instalador | instalador | — | en curso |
| 1 | IT-517 reloj en pruebas de Finanzas | pruebas | hueco | en cola |

**Del coordinador:** instalador 2026.12.10.1 generado; falta la demo de aceptación de Ortega (condición G2).

**Por escribir cuando bajen las de arriba:** SYN-06 (tras IT-503), TAL OC-11, marca de unidad de SPEC-VEN-004 en TER, CAT-002 (es V2).

**Fuera (esperan datos de Ortega, cliente o terceros):** timbrado real, factura consolidada, indicadores de taller con horas hábiles, tablero por rol, citas, central en hospedaje real.

**Resuelto en IT-502 (crm/0006):** recordatorios de CRM repetidos tras purgar avisos.

**Por escribir también:** escritura cerrada en CORE y CAT cuando el central administra el dato (D-503-2, tras IT-503).

**Por escribir (revisión de IT-507, antes de V1):** (a) cargar CAT e INV en el central y conectar la línea base de INV y CAT (§8.6 no está cerrado); (b) eventos de INV completos: negativo pendiente, reserva del movimiento, vigencia de reserva y recepción de red (SPEC-SYN-002 §7.3 y §13.3); (c) en la ficha de IN6, que SYN toma el primer aplicador por tipo.

**Resuelto (IT-516, PR 355):** el instalador ya coloca la clave pública de versiones (DEC-261); falta la instalación real (G2).

**Por escribir (IT-511):** alta urgente en mostrador con marca «por revisar» (DEC-140, N2); registrar `syn.dato.lo_administra_el_central` y las rutas cerradas en catalogo-api.md.

**Antes de enlazar una sucursal real al central (revisión de IT-511, Ortega debe saberlo):** (1) sección de versión de CAT (precios, catálogo y descuentos; SPEC-SYN-002 §8.5), porque con IT-511 la sucursal enlazada no puede cambiar catálogo ni precios; (2) alta urgente en mostrador con marca «por revisar» (DEC-140, N2); (3) salida local si la adopción se queda a medias o el central no responde; (4) un 409 guardado con su clave de idempotencia se repite aunque se revoque el enlace; (5) decidir si habilitar o deshabilitar módulos se cierra (SPEC-SYN-004).

**Por escribir (tras fusionar IT-511):** en catalogo-api.md, el código `syn.dato.lo_administra_el_central` (409) y las 40 rutas cerradas; los `syn.enlace.*` y `syn.linea_base.*` que faltan en la tabla de errores de Sincronización.

**Por escribir (revisión de IT-518):** al activar la versión de CAT, `SeQuita` borra códigos y conversiones que la sucursal agregó a conceptos o unidades del central; resolverlo junto con la escritura cerrada de CAT (IT-511). Descuentos (§7.2) en VEN y las imágenes por resumen (§8.5) quedan para fichas propias.

- IT-523 (PR 364) PASA: al programar OC-16 validar `tal.devolucion.consumo_clasificado` (nace tal_consumo_no_cobrado); en OC-12 las pruebas usan costos enteros (L42: usar decimales distintivos) y sin INV una devolucion noVendible guarda almacenDestinoId sin validar; volumen de GET surtido-pendiente (300x10 en 1 s) sin medir; filas para catalogo-api.md en la ficha IT-523 «Para catalogo-api».

- IT-526 (PR 367) PASA: menores: AutorizarPresupuesto.cs:205 responde 500 en vez de 409 si la carrera llega al indice unico (hoy no se alcanza); sin prueba de dos correcciones a la vez; sin prueba de recomendacion que vuelve a rechazarse. Duda de especificacion para CRM V1 (SPEC-CRM-002 §8): filtrar tal.orden.rechazada por esComplementario y ordenEstado. Filas de catalogo-api para OC-12 y OC-13 en las fichas IT-523 e IT-526.

- IT-527 (PR 368): pendientes: (1) decision de negocio por confirmar con Ortega: si el central publica una regla de descuento cuya vigencia deja fuera lo ya vendido, hoy la sucursal la acepta (lo vendido guarda su copia); (2) sin linea base de VEN (§8.6, modo adoptar); (3) no se valida que existan concepto y categoria al activar; (4) catalogo-api.md: 409 syn.dato.lo_administra_el_central en POST y PUT /ven/reglas-descuento.

- IT-529 (PR 370): pendientes: el documento por origen (taller) y la linea con precio convenido sin precio de lista publican categoria y marca nulas (CalcularPrecios.cs; decidir de donde sale el nombre de la categoria); corregir SPEC-VEN-001 «Datos que el modelo no guarda» (DEC-143) y el cuerpo de LineaDeEvento; falta aplicar ven.documento.* en el central (otra ficha).

- PAC: `has_more` ya lo lee la búsqueda tras clave vencida (IT-533, fusionada); falta la consulta por UUID y la prueba del sobre completo: IT-751 (2026-12-21).

- Guiones (2026-12-12, fallas que ya estaban): `probar-grupos-ci.sh` espera grupos sin «reportes» (4 casos) y `antes-de-revisar.sh` no expande llaves `{a,b}` en la reserva (da falsos FUERA; `antes-de-entregar.sh` sí).

- IT-534 (hueco de contrato): `LineaOrdenDto` no devuelve `descuentoManual`; al editar una línea donde ganó otro descuento se pierde el manual. Ficha de servidor TAL, después de OC-16.
- IT-534 revisión: PASA. El hueco `descuentoManual` pide ficha de servidor TAL (cambia SPEC-TAL-002 §6.1 `LineaOrden`): la especificación la ajusta el coordinador al escribir la ficha.

- Alta urgente en mostrador (DEC-140): SPEC-CAT-003 Aprobada (DEC-264). IT-545 lista; IT-547 (pantalla) en curso.
- IT-536 revisión: menores de prueba (BR-TAL-018 con tramos `retrabajo`; retrabajo con técnico inactivo o sin asignar; actividad en línea cancelada). Van en IT-540 junto con la fila 21 de IT-531. Decidido (DEC-263): quien solo diagnosticó sí puede liberar.
- IT-544: la línea con copia firme por origen (taller) queda sin categoría ni marca, contra DEC-143 (2); con precio convenido sin precio de lista solo falta la categoría. Decidido (DEC-267): se toman del concepto de CAT; ficha de VEN por escribir (tras IT-541).

**Orden (2026-12-12):** servidor, un programador a la vez: IT-541, IT-545, IT-546, IT-548, IT-549, IT-542. Taller en serie: IT-540, IT-538, IT-539, OC-19a, OC-19b, OC-20, OC-29, OC-30 (OC-19 con N3 entregar con saldo autorizado por el gerente y N7 sin registro en E2, por DEC-265; N2, N5 y N6 siguen de Ortega o contador). Pantallas sin dependencia: OC-24 y OC-25 (tras IT-547).
- IT-541 revisión: PASA. Por escribir IT-551 (VEN central, tras IT-542): aplicar `ven.devolucion.*` (hoy el documento devuelto queda atrasado); comprobar motivo y autorización de la misma empresa (§8.3.6; cliente y almacén quedan como deuda, sin contrato en el central); y, por delegación (DEC-265), añadir `autorizacion_credito_id` y observaciones de cancelación a los eventos y a §13.2.
- IT-547 (PR 383) PASA. Antes de fusionarlo (tras IT-545): contrastar contrato y corregir (a) Escape/Cancelar descarta sin preguntar si solo hay nombre, código, unidad, impuestos o marca; (b) con el ticket congelado la pieza se crea y no entra, sin avisar; (c) «dar de alta en el catálogo» pierde código de barras, precio, costo y nota; (d) un 422 no marca el campo.

**Fichas escritas (2026-12-12):** OC-19a = IT-553, OC-19b = IT-554, OC-25 = IT-555 (tras IT-552), VEN devoluciones = IT-551 (tras IT-542). N2, N5 y N6 siguen de Ortega, contador o legal y no bloquean.

- IT-552: entregada; huecos: IT-557 (líneas sin importes, DEC-265), aviso «sin conexión» con botones bloqueados y actuar o cancelar en teléfono (con OC-25 o después).
- IT-552 revisión: NO PASA solo por el hueco del servidor. PR 385 en borrador hasta IT-557 (servidor y luego `refacciones-lectura.ts`, con la columna «devuelta»). Ficha común posterior: aviso «sin conexión» en todo Taller.
- IT-545 entregada. Para IT-547 (pantalla): añadir `cat.alta_urgente.sin_central` en `codigos-de-error.spec.ts`. Por DEC-265 (IT-545): Dirección (consulta) sin el permiso de alta urgente; `autorizacionId` opcional; el código interno se cruza contra barras.
- IT-542 entregada: los aplicadores del central para `ven.anticipo.*` y `ven.cotizacion.*` son IT-558 (en curso) (devoluciones ya en IT-551); sin ellos la conciliación marca diferencia. Anotar el exportador en `Modulos/Ventas/LEEME.md` (IT-551).
- IT-561: recorridos (nunca habían pasado). Revisar también los flujos programados en el control de cada hora.
- IT-561: en prueba en GitHub. Fallos de producto: IT-562 (fecha del aparato) e IT-563 (parámetro de antigüedad sin definición). El aviso que tapa campos en reportes parece falso positivo: confirmar con la captura de la corrida.
- IT-562 (ampliada): después, ficha para las demás pantallas que usan la fecha del aparato (cotización de compra, facturar, campo de clave, devoluciones, venta de mostrador, indicadores CRM, kárdex, historial de costos).
- IT-558 entregada: recibido y devuelto de anticipo sin aplicar (faltan datos en el evento); van en IT-551, que es condición para enlazar una sucursal real.
- IT-563 (commit local 1428ebfc): el parámetro ya existía (IT-469); solo prueba y comentario. Sube cuando haya lugar en la CI. Pendiente: que recorrido/reportes.mjs lo fije por PUT (texto) en vez del INSERT.
- IT-540 PASA (commits locales en su rama; PR al haber lugar en la CI, junto o antes de IT-538). Menor para ficha: quien no tiene tal.importe.consultar y edita una línea la guarda sin el descuento manual (ya pasaba antes).
- IT-555 entregada (sin revisar). Por resolver: el alta de técnico lee /core/usuarios y un jefe de taller sin permiso de CORE recibe 403; recomendación (DEC-265): ruta propia en TAL que liste usuarios asignables, con el permiso de técnicos. Falta ficha.
- IT-545: mutaciones corridas, 6/6 mueren; una variante sobrevive (filtro de empresa en el cruce con código interno): la prueba va en IT-546.
- Revisadas y esperando lugar en la CI (tope 2 de servidor): IT-546 (PASA), IT-562 (PASA), IT-563; IT-551 en ciclo 2. Orden: IT-546, IT-562, IT-551, IT-563.
- IT-565 PASA; PR detrás de IT-562. Menor pendiente: ventas/LEEME-correcciones.md línea 13 y la fecha del aparato en fiscal/campo-de-clave antes de llegar el contexto.
- IT-539 PASA; PR detrás de IT-538 (#399).
- IT-548 PASA; sin PR, por lugar en la CI.
- IT-568/569 escritas. Contrato de estado de pago y garantías agregado a IT-553. IT-568 (calidad) sale al fusionar PR 398.
- Menor IT-568: «Cerrar revisión» descarta capturas sin confirmar (calidad.ts:92); el aviso de trabajo propio puede no salir tras reasignar.
- IT-553 PASA (ciclo 2); PR detrás de IT-539 (#403). IT-554 en curso.
- IT-549 PASA; sin PR, por cupo de CI. Menor: se puede unir a un sustituto por_revisar (cadenas A→B).
- IT-554 NO PASA ciclo 1 (falta prueba 13.11); en corrección.
- IT-554 aceptada por el coordinador (DEC-105): lectura PASA, prueba 13.11 verde según el programador; la confirma la CI. PR detrás de IT-553.
- IT-568 B en revisión. DEC-265: cerrar con cobro exige tal.importe.consultar (no se cambia el servidor); sin vista previa del total con «no cobrado», llega en el 422.
- IT-568 C en revisión: vista previa del complementario con POST totalEsperado 0 (aceptada si no puede escribir). Nuevo cierre con principal cancelado y nada sin cobrar espera IT-569 (entrega, volviendoACerrar).
- IT-571 B PASA; PR detrás de IT-565.
- IT-572 PASA; PR cuando haya cupo (antes de IT-568 C).
- IT-568 C PASA (ciclo 2); PR solo después de fusionar IT-572.
- En curso: IT-569 B (entrega) e IT-571 A.
- IT-571 A aceptada (DEC-105): lectura PASA, 14/14 según el programador; confirma la CI. PR detrás de IT-568 C.
- IT-569 B PASA. Orden de subida: 406 (IT-553), IT-572, IT-568 C, IT-571 A, IT-569 B.
- SPEC-TAL-004 §5.1 corregida: garantías con consultar_todas, como §6.1 (DEC-265).
- IT-569 C PASA por lectura (CI confirma); menores: rechazo del PDF con mensaje genérico, orden de garantías con más de 100. PR detrás de IT-569 B.
- PR 404 fusionado; abiertos 408 (IT-572) y 409 (IT-565).
- IT-567: DEC-265, ruta propia GET /tal/tecnicos/usuarios-asignables (tal.asignacion.administrar, solo id y nombre). En revisión.
- IT-567 PASA; PR detrás de IT-554.
- IT-570 en revisión; IT-573 en curso con D1–D4 aprobadas como recomienda la ficha (DEC-265).
- IT-570 PASA (DEC-265: 403 de VEN al editar línea con descuento sin ven.descuento.manual, aceptado); PR detrás de IT-567. PR 409 fusionado.
- IT-573 PASA; en curso IT-574 (pantalla) e IT-575 (DEC-265: D1-D4).
- PR 406 fusionado (IT-553). En CI: 408, 411 (IT-554). Después: IT-567, 570, 573 (apiladas), 548, 551, 563, 549.
- IT-574 aceptada (DEC-105): revisor sin bloqueantes por lectura; 206/206 y 4 mutaciones según el programador. PR tras IT-573 y PR 412.
- IT-575 en revisión.
- En curso: IT-576 (pantalla, sobre IT-574) e IT-577 (sobre IT-575, D1-D3 como recomienda, DEC-265).
- IT-575 PASA. Menor (a) sin cambio (DEC-265): las recomendaciones abiertas de órdenes canceladas sí salen, como en IT-577 D2. Menor (b): faltan dos pruebas de 404/permiso de sección. PR detrás de IT-573.
- IT-576 en revisión (filtros de técnico y bahía salen de las tarjetas: aceptado, DEC-265). PR 413 abierto (IT-579).
- IT-576 PASA. PR tras 573, 575 y 574. Menor: en angosto la columna puede saltar al refrescar.
- Fichas en reserva: IT-578, IT-580 (OC-31), IT-581 (OC-32), IT-582 (OC-28). Consultar IT-581 (REP y giro) al lanzarla.
- IT-577 en revisión; IT-578 en curso, encadenada.
- IT-577 PASA (ciclo 2). Reserva ampliada por el coordinador a la fila Importe de SPEC-TAL-005 §5.1 (P4: última versión que rechazó; DEC-265). PR tras IT-575.
- IT-580 en curso, encadenada sobre IT-577 (D según recomendación, DEC-265).
- Reserva de IT-578 acotada: no incluye DocumentosPorSeguirDeTaller.cs (lo tiene IT-580).
- IT-578 en revisión.
- IT-580 escrita, falta verificar. Reserva ampliada: frontend/herramientas/recorrido/navegador/crm.mjs. «Conversión de cotizaciones» en indicadores: pendiente para otra ficha.
- IT-578 PASA. Antes de su PR: caso de otra empresa en los otros tres métodos (ConsultasTaller.cs:52,87,120), después de verificar IT-580. Para OC-32: alcance de solo asesor y suma por moneda (:105).
- IT-581 en curso, encadenada sobre IT-578.
- Orden de Ortega (2026-12-13): generar el instalador (flujo `liberacion`, versión por fecha) cuando el taller esté completo en `main`: paquetes A, C y D de docs/estrategia-avance.md y la demo IT-582. OC-21 (citas) no cuenta: espera al cliente.
- PR 411 fusionado (IT-554). Paquete A (IT-567, 570, 573, 575, 577, 578) en verificación en iter/paquete-tal-servidor.
- Paquete A verificado y en PR; IT-583 en curso sobre él.
- IT-580 e IT-581 en revisión. Falta en CI el grupo completo de CRM y Reportes.
- IT-581: lectura sin bloqueantes; aceptada con las pruebas del programador y la CI del paquete D (DEC-105). Menor de la página vacía en corrección.
- IT-580 aceptada (ciclo 2 verificado por el coordinador; lint lo corre la CI). Paquete D (580+581) tras fusionar 415.
- Fichas en reserva: IT-582, 584 (SYN-06), 585 (licencias L1), 586 (portal P1), 587 (CI). Antes de lanzar 585/586: conciliar en SPEC-SYN-003/004 el encabezado «Aprobada (DEC-140)» con la tabla «Pendiente».
- DEC-270: demo con datos realistas en todos los módulos (IT-588, tras IT-583). El instalador espera también IT-588.
- IT-583 entregada, en revisión. IT-589 (banderas solo en la demo: taller y fis) en curso sobre IT-583. PR 413 fusionado.
- IT-589 PASA (las specs y el bloque Windows los confirma la CI del paquete de la demo).
- DEC-271: sandbox de timbrado. IT-590 (verificar) entra al primer puesto libre; IT-591 (demo lista para timbrar) tras 588-590. El instalador espera también IT-591.
- Paquete B verificado y en PR. IT-590 en curso.
- IT-583 aceptada (ciclo 2). IT-588 en curso sobre 589+583.
- IT-590 entregada: el sandbox timbra, el adaptador no (hallazgos en la guía). IT-592 lo corrige; IT-591 la espera.
- Autorización de equipos: Ortega se inclina por la opción C; guardada para revisar (docs/propuestas/equipo-autorizado-una-sola-vez-2026-12-13.md). Sin fichas ni programación.
- 12:15: MySQL reiniciado y ajustado (6.7 → 0.8 GB). IT-593 (pruebas en paralelo) lanzada.
- 19:20: en curso IT-584 (SYN-06), IT-585 (licencias L1), IT-595 (demo: cotizaciones y órdenes). Sin generar instalador hasta que Ortega lo indique. PR 421 y 422 en CI.
- 20:30: en curso IT-586 (portal P1), IT-596 (precios por sucursal), IT-598 (unidad en venta). Reserva: IT-597; IT-599 y 600 redactándose. PR 423 y 424 en CI.

**Fichas escritas el 2026-12-17 (tras IT-725):**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| 1 | IT-726 `icacls /T` de Windows sin uniones (seguridad; revisión Opus, DEC-170) | instalador Windows | — | **lanzable** |
| 2 | IT-727a el alta compara la identidad y falla cerrada (H-1; seguridad, revisión Opus) | servidor | enmienda E-1 de la ficha, que registra el coordinador por DEC-265 | lanzable al registrar E-1 (archivos disjuntos con IT-726) |
| 3 | IT-727b línea base al adoptar: retención del envío y `subir-linea-base` (H-5) | servidor | IT-727a fusionada (mismos archivos) | en cola |
| — | IT-727c adoptar los identificadores de la sucursal (H-1 de fondo) | servidor | D-1 a D-5 de Ortega y enmienda de SPEC-SYN-002/003 | **BLOQUEADA** |

**Fichas escritas el 2026-12-18 (instalador; disjuntas entre sí y con IT-727a e IT-729):**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| 1 | IT-728 Windows: borrar y copiar sin seguir uniones (instalar IN-4, respaldo, restaurar, desinstalar, restablecer); enlaces duros solo investigación (compleja, seguridad; revisión Opus, DEC-170) | instalador Windows | — | **lanzable** |
| 2 | IT-731 Linux: endurecimientos bajos de IT-716/717 (`cifrado.sh` y central; compleja; revisión Sonnet) | instalador central + `linux/lib/cifrado.sh` | — | **lanzable** (en paralelo con IT-728) |
| 3 | IT-730 macOS: `wc -l`, `tar --wildcards` y `mysqldump` vía Docker en la demo (simple salvo la credencial) | `instalador/demo/**` | — | **lanzable** (ligera; su corrida completa en la Mac es trabajo pesado: una a la vez) |

**Ficha escrita el 2026-12-18 (catálogo; pedida por el dueño):**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| — | IT-732 impuestos en la importación de productos y precios: columna `impuestos` con claves del catálogo, separadas por `\|` (compleja, dinero: revisión Sonnet + Opus, mutaciones M1–M11) | servidor CAT + plantilla 08 | aprobación del dueño de `docs/propuestas/enmienda-spec-cat-importacion-impuestos.md` (D-1 a D-9) | **BLOQUEADA** (cambio de especificación; reserva disjunta con todas las abiertas). Después: ficha de pantalla (programador-2) para `COLUMNAS_DE_LA_PLANTILLA` |
- IT-733 (lista, sin lanzar; tras fusionar IT-727b): `nueva-epoca` y `DetenerAsync` no deben quitar la retención de línea base. Ficha `docs/iteraciones/IT-733.md`.
- IT-734 (lista, sin lanzar, simple): menores de `probar-central-linux.sh` de IT-715. Ficha `docs/iteraciones/IT-734.md`.
- IT-735 (lista, sin lanzar, compleja, revisión Opus; tras IT-734): endurecimiento de unidades systemd del central, MySQL y Caddy. Ficha `docs/iteraciones/IT-735.md`.
- IT-730 (parcial en curso 2026-12-20: guiones y LEEME de la demo en macOS; la corrida completa A-3 queda para cuando baje la carga).

**Noche del 2026-12-20 al 21 (21:00–09:00, orden de Ortega; estrategia en `docs/estrategia-trabajo-nocturno.md`).**
Tope: 1 programador pesado (servidor .NET) + 1 ligero (pantallas, Windows que solo prueba en GitHub, documentación) + 1 revisor;
corridas pesadas por la fila única (`probar.sh`). CI al empujar (Linux en borrador; Windows al dar PASA el revisor).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-736 confirmar versión sin `ex.Message` y `syn.version.confirmar` acotado (compleja, seguridad; revisor Sonnet) | servidor SYN | pesado | — | **lanzable** |
| 2 | IT-739 Windows: servicios sin `SeImpersonatePrivilege` (`sc.exe privs`) (compleja, seguridad; revisor Opus) | instalador Windows | ligero (solo CI) | — | **lanzable** (en paralelo con IT-736) |
| 3 | IT-738 portal: restaurar conserva la nota ante 422, aviso de emergencia con nombre, 409 al rechazar (simple) | pantallas | ligero | — | lanzable al liberarse el carril ligero (o en paralelo si la medición lo permite: su `ng test` filtrado usa la fila única) |
| 4 | IT-737 pruebas de borde del portal (403 historial, 8 KB, tope 20, diferencias) (compleja, solo pruebas; revisor Sonnet) | servidor SYN | pesado | IT-736 fusionada (mismo módulo) | en cola |
| 5 | D-1 documentación sin código: `catalogo-api.md` (evento `core.sesion.registrada` de IT-690; `sucursalEmisoraId` de IT-686; rutas de lectura de IT-703), `Modulos/Catalogo/LEEME.md` (rutas del portal de IT-702/703), `Modulos/Core/LEEME.md` (firma de `PuedeAgregarAsync` con `repone`, IT-685). Cotejar cada línea con el código | documentos | ligero | — | lanzable cuando haya hueco ligero |
| 6 | IT-730 A-3/A-4 (regenerar la demo en la Mac con Docker, ~10 min) | demo | pesado exclusivo | `antes-de-lanzar.sh` en PASA y fila libre; mejor 02:00–05:00 | en cola |
Siguen BLOQUEADAS (no lanzar): IT-727c (D-1…D-5), DEC-292, autorización de terminales (DEC-277).

**Fichas escritas el 2026-12-21 (planificador; portal por DEC-277 y documentación del operador).** Revisado contra `pendientes-por-construir.md`: los menores de seguridad que quedaban (IT-690 `accesos`, IT-674 permisos en ruta, CI de Windows con guiones hijo) ya están resueltos en `main` (IT-710, IT-675/676/677, IT-739); el resto espera a Ortega o es de bajo valor (`RespuestasApi` ya resuelto a mano en la ruta).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-740 portal: auditoría `GET /portal/auditoria` (CORE; compleja, seguridad; revisor Sonnet; mutaciones M1–M6) | servidor CORE | pesado | D-1 (PR 574) fusionada | lanzable al fusionar 574 |
| 2 | IT-742 portal: pantalla «Auditoría» contra el contrato de IT-740 (simple) | pantallas portal | ligero | contrato de IT-740 (fijo en su ficha); se fusiona después de IT-740 | **lanzable** |
| 3 | IT-743 guía del operador del portal `docs/guias/guia-del-portal.md` (simple, solo documentación) | documentos | ligero | — | **lanzable** |
| 4 | IT-741 portal: existencia en red `GET /portal/existencias` (INV; compleja, inventario; revisor Sonnet; mutaciones M1–M6) | servidor INV + `AnfitrionCentral.cs` | pesado | IT-740 fusionada (comparte `PortalAlcancePruebas.cs` y `catalogo-api.md`) | en cola |

**Fichas escritas el 2026-12-21 (planificador, segunda tanda; disjuntas entre sí y con IT-741).**
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-744 portal: pantalla «Existencia en red» contra el contrato de IT-741 (simple; Haiku; sin revisor) | pantallas portal | ligero | contrato de IT-741 (fijo en su ficha); se fusiona después de IT-741 | **lanzable** |
| 2 | IT-746 portal: GUID en el alta de credencial de emergencia, prueba de lectura vieja y `soloLectura` por empresa en política de precios (simple; Haiku; sin revisor) | pantallas portal | ligero | — | **lanzable** (en paralelo con IT-744: otro agente) |
| 3 | IT-745 central: topes de cuerpo del portal (8 KB y 1 KB) probados contra Kestrel real (compleja, seguridad, solo pruebas; Sonnet; revisor Sonnet; mutaciones M1–M3) | pruebas servidor | pesado | carril pesado libre (tras IT-741 en la Mac) | en cola |

**Fichas escritas el 2026-12-21 (planificador, tercera tanda; DEC-296; disjuntas entre sí y con IT-740 a IT-746, IT-749 y el PR 583).**
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-752 CAT: importación asigna impuestos (columna `impuesto` + impuesto por omisión); sustituye a IT-732 (compleja, dinero; Sonnet; revisor Sonnet + Opus; M1–M14; migración `cat/0007`) | servidor CAT | pesado | — | **lanzable** |
| 2 | IT-750 FIS/VEN/TAL: unidad en la descripción de cada concepto (individual y consolidada) y documento del taller con su unidad (compleja, fiscal y dinero; Sonnet; revisor Sonnet + Opus; M1–M8) | servidor FIS, VEN, TAL | pesado | — ; **fusión sujeta a P1 y P2 de Ortega** (lo ve el cliente) | **lanzable** |
| 3 | IT-751 FIS: `has_more` en la consulta por UUID y prueba del sobre completo, sin credenciales (compleja pequeña; Sonnet; revisor Sonnet; M1–M3) | servidor FIS (adaptador) | pesado ligero | — | **lanzable** |
Pendiente de ficha: ticket o comprobante comercial con la unidad (programador-2) **después de fusionar IT-749**; pantalla de importación con la columna `impuesto` y los tres contadores (programador-2) después de IT-752.

**Fichas escritas el 2026-12-21 (planificador, cuarta tanda; disjuntas entre sí, con PR 588/IT-752 e IT-753; pruebas pesadas en GitHub, DEC-298).** Cubre los dos «pendiente de ficha» de la tanda anterior. Categoría E de la auditoría de IT-747: tarjetas con botones, no grids maestros; sin ficha.
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-754 ticket 80/58 mm y Carta con la unidad del documento («— Unidad: id, descripción», DEC-297); `documento.unidad?` en `GET /pos/comprobantes` (compleja; Sonnet; revisor Sonnet; M1–M6) | POS + pantallas de ventas | ligero (+ integración en GitHub) | IT-749 e IT-750 (fusionadas) | **lanzable** |
| 2 | IT-756 fase B de IT-747: `tabla-reporte` y resultados de `venta-mostrador` por clave, fila `ui-tabla` del LEEME (compleja; Sonnet; revisor Sonnet; M1–M5) | pantallas | ligero | IT-747 A e IT-748 (fusionadas) | **lanzable** (en paralelo con IT-754) |
| 3 | IT-757 portal: 403 propios de cajas, reasignar e historial de PCs (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M3) | pruebas servidor | GitHub | — | **lanzable** |
| 4 | IT-755 pantalla de importación: columna `impuesto`, aviso del impuesto por omisión y tres contadores (simple; Haiku; sin revisor) | pantallas CAT | ligero | contrato de IT-752 (fijo); **se fusiona después de PR 588** | **lanzable** |

**Fichas escritas el 2026-12-21 (planificador, quinta tanda; disjuntas entre sí, con IT-753 y con el PR 591; pruebas pesadas en GitHub, DEC-298).**
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-761 portal: `frescura` en `GET /portal/existencias` (contrato nuevo de CORE implementado por SYN; compleja; Sonnet; revisor Sonnet; M1–M4) | servidor INV/SYN/CORE | pesado (integración en GitHub) | IT-741 (fusionada) | **lanzable** |
| 2 | IT-760 FIS: pruebas de escape XML (`& < " '`) y de transición de la descripción con unidad (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M3) | pruebas servidor | GitHub | IT-750 (fusionada) | **lanzable** |
| 3 | IT-762 SYN: pruebas de borde del alta de PC por orden (`codigo_repetido`, `transicion_invalida`, sucursal inexistente) (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M3) | pruebas servidor | GitHub | — | **lanzable** |

**Fichas escritas el 2026-12-21 (planificador de pantallas; disjuntas entre sí y con PR 591/595/596/597/598, IT-753 e IT-763 a IT-766).** Cotejo: los menores de pantalla de taller y ventas de esta cola (calidad, PDF de entrega, garantías >100, 409 de rechazar, sin conexión en taller) ya están en `main`; la selección persistente está completa (A, B; E decidido sin ficha) y el doble clic de IT-748 cubre los grids con «Agregar»; kárdex e historial de costos siguen el día del equipo por DEC-218 (sin ficha).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-768 guarda de accesibilidad en toda la aplicación y el portal; corrige estados de cuenta (impresión), factura consolidada y segmento (simple; Haiku; M1–M4) | pantallas + `herramientas/` | ligero | — | **lanzable** |
| 2 | IT-769 historial de PC: tipos (`altaPc`, `renombrarPc`, `reasignarPc`) y estados (`rechazada`; fuera `entregada`/`fallida`) como el servidor (simple; Haiku; M1–M2) | pantallas portal | ligero | — | **lanzable** |
| 3 | IT-770 portal: pruebas del código de alta (M1 y M8 de IT-697) y sin conexión en Versiones (simple, solo pruebas; Haiku) | pruebas portal | ligero | — | **lanzable** |
| 4 | IT-767 existencia en red muestra `frescura` por sucursal (simple; Haiku; M1–M4) | pantallas portal | ligero | contrato de IT-761 (fijo); **se fusiona después de PR 598** | **lanzable** |

**Fichas escritas el 2026-12-21 (planificador de servidor; disjuntas entre sí, con IT-753, PR 591/595/596/597/598 e IT-767 a IT-770; pruebas pesadas en GitHub, DEC-298).** Cotejo contra `main`: ya resueltos y fuera de la cola los menores de `BajarCambios` (IT-625), carrera de `AutorizarPresupuesto` (captura de llave repetida), categoría y marca del documento por origen (DEC-267), concurrencia de políticas (IT-712), `RolesDeOrigenPruebas` (IT-736) y el 409 de emergencia (resuelto en la ruta). Saltados: aplicadores AUT/REP (su registro es `AnfitrionCentral.cs`, reservado por IT-753), saldos iniciales de proveedores (SPEC-FIN-002 DN-17 sin contrato: hace falta enmienda como la de SPEC-FIN-001 §14, dinero, decisión de Ortega), menores de FIN en el central (IT-658: cruzar sucursales en referencias es decisión de negocio), consolidado de REP (§5.5, `rep.consolidado.dias_maximos` pendiente de dato) y unir a un sustituto `por_revisar` (IT-549, producto).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-764 Taller: pruebas de borde del expediente (404 de otra empresa, 403 y sección sin `consultar_todas`), volumen de surtido pendiente y recomendación citada por dos líneas (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M5) | pruebas servidor TAL | GitHub | — | **lanzable** |
| 2 | IT-763 demo: saldo a favor aplicado al documento del taller; RC-04 lo reconoce y `fin_saldo_favor_aplicacion` deja `sinDatos` (compleja; Sonnet; revisor Sonnet; M1–M4) | herramientas-demo | ligero + regeneración pesada exclusiva | — | **lanzable** |
| 3 | IT-766 CAT: bandeja de altas urgentes con consultas fijas por página y prueba del filtro de empresa en `Alcance` (compleja; Sonnet; revisor Sonnet; M1–M5) | servidor CAT | pesado (integración en GitHub) | — | **lanzable** |
| 4 | IT-765 CORE: tope `usuarios` por empresa y por sucursal al reactivar y al dar el primer rol (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor CORE | GitHub | — | **lanzable** |

**Fichas escritas el 2026-12-21 (planificador, mezcla; disjuntas entre sí, con IT-753, IT-761/PR 598, IT-763, IT-767 y PR 591, 595–604; pruebas pesadas en GitHub, DEC-298).** Cotejo: la mayoría de los componentes de inventario, caja y taller «sin spec propia» ya se prueban desde la spec de su pantalla madre (`inventarios/teclado.spec.ts`, `ajustes.spec.ts`, etc.), y NFR-REN-01 a 06, NFR-INT-05 y CP-CORE-66 ya tienen prueba (la matriz está atrasada en CP-CORE-66): sin ficha. Huecos reales: IT-582 parte B (recorrido de taller por la interfaz, nunca hecho), CP-TAL-54 (tableta, sin traza), la mitad «cobro de una orden» de `diseno-interfaz.md` §10, NFR-INT-04 (sin prueba) y dos menores de revisión (IT-686 dos bases, IT-695 volumen). Saltados: DEC-292 (sin enmienda de especificación), D2 de IT-686 (decisión), comandos de IT-713 (`Anfitrion.Central/`, reservado por IT-753).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-771 recorrido de taller por la interfaz: PI-TAL-01 de punta a punta y CP-TAL-54 a 768 px (compleja; Sonnet; revisor Sonnet; M1–M4) | pantallas/herramientas | ligero (recorrido en GitHub) | — | **lanzable** |
| 2 | IT-773 SYN §8.8: traspaso entre sucursales por `GET /cambios` con dos bases (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor | GitHub | — | **lanzable** |
| 3 | IT-774 NFR-INT-04: llaves foráneas declaradas o documentadas (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor | GitHub | — | **lanzable** |
| 4 | IT-772 recorrido «solo con teclado»: cobrar un documento pendiente (compleja, dinero sin cambio de producto; Sonnet; revisor Sonnet; M1–M4) | pantallas/herramientas | ligero (recorrido en GitHub) | — | **lanzable** (en paralelo con IT-771: archivos disjuntos) |
| 5 | IT-775 portal: volumen del historial de una PC, ≤ 1 s por página (compleja, solo pruebas; Sonnet; revisor Haiku; M1–M3) | pruebas servidor | GitHub | — | **lanzable** |

**Fichas escritas el 2026-12-22 (planificador; disjuntas entre sí y con PR 606, 609, 611, IT-763, IT-771 e IT-764b; pruebas pesadas en GitHub, DEC-298).** Cotejo: PI-INV-01 a 06 son las únicas filas de `pruebas-integracion.md` sin traza en las pruebas (CP, AC y PS de dinero e inventario ya trazan todas). Saltados: separación del permiso de PCs (DEC-283 O1): SPEC-SYN-001 §5 y SPEC-SYN-003 §6 siguen pidiendo un solo `syn.dispositivo.administrar`; partirlo cambia el catálogo de permisos y necesita enmienda que nombre el permiso nuevo (seguridad, Opus, decisión del coordinador o de Ortega). Purga a 12 meses (IT-723): sigue bloqueada por la enmienda de DEC-292 parte B. Fallas del 443 y `digest-mismatch` del central: ya resueltas por IT-759/759b. Pruebas de IT-688, IT-702, IT-705 e IT-737 marcadas como faltantes en pendientes: ya existen (pendientes atrasado).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-777 NFR-INT-04, llaves foráneas de INV, CAT, TER, CRM y REP (15 columnas; modelo-lógico §8 prevalece; riesgo: tablas no replicadas al central) (compleja; Sonnet; revisor Sonnet; M1–M4; migraciones) | servidor, migraciones | pesado (integración en GitHub) | IT-774 (fusionada) | **lanzable** |
| 2 | IT-778 PI-INV-01 a 03 literales: costo promedio, conteo con venta intermedia, reserva que vence (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor INV | GitHub | — | **lanzable** |
| 3 | IT-779 PI-INV-04 a 06 literales: traspaso con recepción parcial, 1 000 operaciones concurrentes, devolución a proveedor (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor INV/COM | GitHub | — | **lanzable** |
| 4 | IT-780 abono real con muchas aplicaciones contra el tope de `filas` del central: medido, por debajo aplicado, por encima en revisión (compleja, solo pruebas, dinero; Sonnet; revisor Sonnet; M1–M3) | pruebas servidor FIN/SYN | GitHub | — | **lanzable** |
Siguiente ficha de llaves (VEN/POS/FIN, 67 columnas) **después de fusionar IT-777**.

**Fichas escritas el 2026-12-22 para OpenCode (planificador; tras IT-753/PR 619; disjuntas entre sí y con PR 609, 612, 616, 618, 619 e IT-780; pruebas pesadas en GitHub, DEC-298).** Cotejo contra `main`: (a) aplicadores AUT y REP **descartados**: AUT publica eventos informativos de campos sueltos sin `filas` (vínculos, números alternos, aplicaciones, referencias, versión; su catálogo de referencia lo administra el central por versión, §5) y REP solo publica `rep.exportacion.solicitada/terminada` (bitácora de exportaciones; su `filas` es un conteo, no una copia): no replican datos que el central deba aplicar; aplicar AUT exigiría primero una enmienda de §7.3/§13 que defina sus filas. (b) Sección de versión de CAT (§8.5) **ya hecha** (`SeccionDeVersionDeCatalogo.cs`, IT-518; descuentos en `SeccionDeVersionDeDescuentos.cs`). (c) Líneas base de FIN, COM y TAL **ya hechas** (IT-662, IT-663 y FIN; `pendientes-por-construir.md` línea ~72 está atrasado). Hueco real: la línea base de CRM, que IT-753 D6 dejó para la siguiente.
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-783 SYN §8.6 y §8.10: línea base y conciliación de CRM (compleja; OpenCode; revisor Sonnet; M1–M5) | servidor CRM | OpenCode (integración en GitHub) | PR 619 fusionado | en cola |
| 2 | IT-784 comandos del central: toda falla sale con 1 y sin cadena de conexión ni pila; prueba de la instantánea vacía (hallazgos 2 y 3 de IT-713) (compleja, seguridad; OpenCode; revisor Sonnet; M1–M6) | servidor central | OpenCode (integración en GitHub) | — | **lanzable** (puede ir antes que IT-783 si 619 tarda) |

**Fichas escritas el 2026-12-22 (planificador; pruebas de servidor de dinero; disjuntas entre sí y con IT-777/PR 616, IT-780, IT-783, IT-784, IT-763 y PR 609, 612, 619, 620; pruebas pesadas en GitHub, DEC-298; revisor Sonnet y Opus en segunda revisión, DEC-170).** Cotejo en `main`: idempotencia de cobro, descuentos no acumulables (unitarias y HTTP), topes de crédito concurrentes, retiros dobles, devoluciones y reembolsos concurrentes, folios y carreras internas de FIN ya están probados; los huecos reales son los de abajo (0 casos concurrentes en sus archivos).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-785 VEN-003: anticipos a la vez (dos aplicaciones, aplicar contra devolver, `aplicacionId` repetido, cancelar y reaplicar, orden de bloqueo) (compleja, solo pruebas, dinero; Sonnet; M1–M4) | pruebas servidor VEN | GitHub | — | **lanzable** |
| 2 | IT-786 POS: reversa de abono por caja, retiro y reembolso en efectivo a la vez; corte y clave repetida (compleja, solo pruebas, dinero; Sonnet; M1–M4) | pruebas servidor POS/FIN | GitHub | — | **lanzable** |
| 3 | IT-787 COM↔FIN-002 §8: cancelar factura o nota de crédito mientras se paga o se aplica; sin interbloqueo (compleja, solo pruebas, dinero; Sonnet; M1–M4) | pruebas servidor COM/FIN | GitHub | — | **lanzable** |

**Fichas escritas el 2026-12-22 (planificador; disjuntas entre sí y con IT-777, 780, 783, 784, 763, 785–787 y PR 609, 612, 616, 619; pruebas pesadas en GitHub, DEC-298).** Cotejo contra `main` `bccebbad3`: NFR-REN-05 ya traza (`TableroYExpedientePruebas`); el patrón de teclado de formularios solo existe en `inventarios/teclado.spec.ts` (conteos incluidos); CP-REP-51/52/53/59/60 sin traza literal (CP-REP-58 fuera: consolidado del central).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-788 documentación atrasada: aplicadores y líneas base del central, `tal_hallazgo` en el LEEME de Taller, corte de `estado-por-modulo.md` (simple; Haiku; sin revisor) | documentos | ligero | — | **lanzable** |
| 2 | IT-789 teclado completo en Crédito y por pagar: ocho formularios de dinero (compleja, solo prueba de pantalla; Sonnet; revisor Sonnet; M1–M4) | pantallas | ligero (`ng test` filtrado; CI) | — | **lanzable** |
| 3 | IT-790 teclado completo en Compras: requisición, orden, cotización, documento, recepción, corrección, devolución y producto del proveedor (compleja; Sonnet; revisor Sonnet; M1–M4) | pantallas | ligero | — | **lanzable** (en paralelo con IT-789) |
| 4 | IT-791 CP-REP-51, 52, 53, 59 y 60 literales (compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M5) | pruebas servidor REP | GitHub | — | **lanzable** |

**Ficha escrita el 2026-12-22 para OpenCode (planificador; sin dependencia; disjunta con PR 609, 612, 616, 619, 621 a 627 e IT-780, 783 a 791; pruebas pesadas en GitHub, DEC-298).** Cotejo contra `main` `47d0a576d`: `PUT /ter/clasificaciones/{id}` y `PUT /ter/tipos-unidad/{id}` son las únicas rutas de escritura de TER sin prueba de integración (los CP-… ya trazan casi todos; los candidatos de pendientes eran viejos o ya resueltos).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-792 TER: edición de clasificaciones y de tipos de unidad (versión, 404, 409, permisos, bitácora, idempotencia; solo pruebas; compleja; OpenCode; revisor Sonnet; M1–M5) | pruebas servidor TER | OpenCode (integración en GitHub) | — | **lanzable** |

**Fichas escritas el 2026-12-22 (planificador; disjuntas entre sí y con IT-777, 780, 783 a 792, IT-763 y PR 609, 612, 616, 619, 621 a 631; pruebas pesadas en GitHub, DEC-298).** Cotejo contra `main` `47d0a576d`: `fiscal/` y `terceros/` no tienen `teclado.spec.ts` (sí `compras/`, `credito/`, `inventarios/`); `ProspectosPruebas` y `EtapasPruebas` de CRM no lanzan peticiones simultáneas.
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-793 teclado completo en Fiscal: certificado, clave, correspondencia, receptor y facturar (compleja, solo prueba de pantalla; Sonnet; revisor Sonnet; M1–M4) | pantallas | ligero (`ng test` filtrado; CI) | — | **lanzable** |
| 2 | IT-794 CRM: prospectos y etapas bajo concurrencia (convertir, corregir, idempotencia, duplicado, nombre de etapa; compleja, solo pruebas; Sonnet; revisor Sonnet; M1–M5) | pruebas servidor CRM | GitHub | — | **lanzable** |
| 3 | IT-795 teclado completo en Terceros: tercero, contacto, dirección, unidad, clasificación y propietario (compleja, solo prueba de pantalla; Sonnet; revisor Haiku; M1–M4) | pantallas | ligero | — | **lanzable** |
| 4 | IT-796 el central ordena los eventos sin agotar la memoria de ordenación: consulta angosta de claves y lectura del cuerpo por id; incorpora IT780_2/3 del PR 629 (compleja, sincronización y dinero; Sonnet; revisor Sonnet, segunda revisión Opus; M1–M4) | servidor | GitHub | — (cierra PR 629 al fusionar) | **lanzable** |

**Fichas escritas el 2026-12-22 para el VPS (planificador; disjuntas entre sí y con IT-783, 792, 795, 796 y PR 609, 612, 616, 622, 623, 629, 631, 635 a 637; pruebas pesadas en GitHub, DEC-298).**
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-797 TAL: surtido de refacciones bajo concurrencia (entregas, devoluciones, cancelar vs entregar; solo pruebas; compleja; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor TAL | VPS (integración en GitHub) | — | **lanzable** |
| 2 | IT-798 INV: ajustes, autorizar y rechazar bajo concurrencia (solo pruebas; compleja; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor INV | VPS (integración en GitHub) | — | **lanzable** |
| 3 | IT-799 CENTRAL: `MensajeSeguro` reconoce espacios alrededor del `=` y `UserID`/`Initial Catalog` (seguridad; compleja; OpenCode; revisor Sonnet; M1–M4) | servidor OpenCode | — | — | **lanzable** |
| 4 | IT-800 AUT: activar y descartar la misma versión a la vez (solo pruebas; compleja; OpenCode; revisor Sonnet; M1–M4) | pruebas servidor AUT | — | — | **lanzable** |
| 5 | IT-801 COM: cancelar/cerrar y recibir la compra a la vez (solo pruebas; compleja; VPS; Sonnet; revisor Sonnet; M1–M4) | pruebas servidor COM | VPS (integración en GitHub) | — | **lanzable** |


**Fichas escritas el 2026-12-22 para el VPS (planificador; funcionalidad de servidor pendiente, no solo pruebas; disjuntas entre sí salvo IT-805 tras IT-804, y con los PR 616, 622, 623, 629, 631, 635 a 641 e IT-799 a IT-801; sin migraciones; pruebas pesadas en GitHub, DEC-298).** Cotejo contra `main` `841afccff`: las rutas de E1 y V1-b/c/d de las especificaciones (CORE-003, COM-002, FIN-002, INV-003, CRM-001/002, AUT-001, POS-001, VEN-002/003) y los eventos de SPEC-SYN-002 §13.2 y §13.3 ya existen. Huecos reales: `adoptar`/`unir` del portal sin ruta (los casos de uso existen), indicadores de taller 7 y 8 de SPEC-REP-002 §5.3, y del portal `GET`/`DELETE /invitaciones` y `/yo/factores` (SPEC-SYN-003 §6). Saltados: indicadores 3 a 6 (calendario, DN-R-04), indicador 9 (precisar «importe cobrado» y servicios de terceros, que no tienen entidad), tablero ejecutivo (DN-R-08), consolidado y comparativo (DN-R-10), acceso de soporte y organizaciones del operador (diseño por precisar), llave WebAuthn y recuperación por correo (decisiones pendientes).
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-802 portal: adoptar y unir altas urgentes (`POST /cat/altas-urgentes/{id}/adoptar` y `/unir`; sustituto no `por_revisar`) (compleja; Sonnet; revisor Sonnet; M1–M4) | servidor CAT/portal | VPS (integración en GitHub) | — | **lanzable** |
| 2 | IT-803 REP: indicadores de taller 7 y 8, ingresos por mano de obra y refacciones (contrato nuevo `IIngresosPorOrigen` de VEN; compleja; Sonnet; revisor Sonnet; M1–M5) | servidor VEN/TAL/REP | VPS (integración en GitHub) | — | **lanzable** |
| 3 | IT-804 portal: listar y cancelar invitaciones (`GET`, `DELETE /invitaciones`; seguridad; compleja; Sonnet; revisor Sonnet + Opus; M1–M6) | servidor CORE/portal | VPS (integración en GitHub) | — | **lanzable** |
| 4 | IT-805 portal: mis factores (`GET`, `POST`, `POST /{id}/confirmar`, `DELETE /yo/factores`; solo factores confirmados al entrar; seguridad; compleja; Sonnet; revisor Sonnet + Opus; M1–M7) | servidor CORE/portal | VPS (integración en GitHub) | **IT-804 fusionada** | en cola |

**Fichas escritas el 2026-12-23 (planificador; verificación de P-07, P-08, P-09, P-13, P-15, P-18, P-26 y P-37 contra `main` `db27156d5`, en `docs/pendientes-por-modulo-y-plan-de-reparto-2026-12-22.md` §«Verificación»; disjuntas entre sí y con los PR 623, 636, 637, 639 a 642 e IT-799 a IT-806; sin migraciones; pruebas pesadas en GitHub, DEC-298).** P-07, P-15 y la mitad de P-09 y P-18 ya están hechos; P-13 y el resto de P-08, P-09 y P-18 son B. Para el VPS no queda pieza A de servidor en estos ocho.
| Orden | Ficha | Tipo | Carril | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-807 `RespuestasApi` responde 409 a `syn.emergencia.activa` y `sucursal_en_linea`; se quita el arreglo a mano de la ruta (compleja, acotada; revisor Haiku; M1–M4) | servidor Compartido/SYN | OpenCode | — | **lanzable** |
| 2 | IT-808 FIN-002: orden de bloqueo candado del proveedor → documentos en pagar, revertir, aplicar saldo y cancelar; cierra M2 de IT-787 sin gancho (compleja, solo pruebas, dinero; revisor Sonnet; M1–M5) | pruebas servidor FIN | OpenCode | — | **lanzable** |
| 3 | IT-809 Terceros: Esc tras el cambio de propietario devuelve el foco (`conservarFilas`; quita el `it.skip` de IT-795) (simple; Haiku; sin revisor; M1–M2) | pantallas | programador-2 | — | **lanzable** |
| 4 | IT-810 Catálogo y CRM: foco tras `releer` en cinco listas, primero se prueba (simple; Haiku; sin revisor; M1–M2) | pantallas | programador-2 | — (tras IT-809 si es el mismo agente) | **lanzable** |
| 5 | IT-811 SYN: los eventos `aut.*` (11) y `rep.exportacion.*` (2) son informativos en el central y se pueden descartar (DEC-299, P-13; compleja; Sonnet; revisor Sonnet; M1–M3) | servidor SYN | programador-1 | — | **lanzable** |

**Hallazgo para decidir (coordinador, P-13):** los eventos `aut.*` y `rep.exportacion.*` de una sucursal enlazada llegan al central sin aplicador y quedan en revisión `sinAplicador` sin poder descartarse (`TiposInformativos` vacía). Opciones: aplicador de acuse sin escritura, declararlos informativos o no enviarlos. Sin ficha hasta decidir.


## Auditoría de fichas y cola por carril (planificador, 2026-12-26; orden de Ortega: VPS y agentes locales a máxima capacidad, siempre ≥2 fichas encoladas por carril)

**Estado real de las fichas IT-780 a IT-907 (contrastado con `gh pr list --state all` y `git log origin/main`; el campo «Estado» de muchas fichas está atrasado y no se corrige una por una).**
- **Integradas en `main`:** IT-782 a IT-802, IT-806, IT-808 a IT-820, IT-828, IT-832, IT-833 y 833b, IT-838, IT-839, IT-840, IT-870 a IT-872, IT-875 a IT-877 (PR 741 y 706), IT-878, IT-879 (en integra), IT-881 a IT-883, IT-885, IT-886 (PR 756), IT-887 a IT-899, IT-902, IT-904 y IT-892 (PR 758; falta solo su ficha, PR 734).
- **Integradas en `integra/autorizacion-fase1`:** IT-841, 841b, 842 a 851 (PR 717), 853 (partes 1 y 2, PR 708 y 750), 857, 893. Falta de la fase 1: PR 716 (IT-852 A, espera 669 en `main`).
- **Con PR abierto (todo en borrador salvo 667, 668, 669, 671, 672, 673, 666):** 656 (IT-803), 661 (IT-804), 666 (IT-821), 667 (IT-822), 668 (IT-824), 669 (IT-825), 671 (IT-823), 672 (IT-827), 673 (IT-807), 674 (IT-829), 677 (IT-834), 679 (IT-831), 684 (IT-836), 685 (IT-835), 690 (IT-826), 710 (IT-874), 716 (IT-852 A), 731 (IT-880), 748 (IT-876b), 759 (IT-905), 760 (IT-906), 761 (IT-907), 762 (IT-910, solo ficha), 734 (IT-892, solo ficha). La cola antigua (656 a 690) la lleva IT-900 (VPS) e IT-901/IT-903 (revisión y fusión).
- **Escritas, sin PR y NO lanzables (puerta sin cumplir):** IT-856 (guía con capturas reales de Ortega), IT-859 (exige ADR-015 aceptado y su especificación; confirmar), IT-860 (exige cero equipos con método `navegador` y aprobación escrita de Ortega), IT-837 y IT-873 (rediseño: duet), IT-781 (choca con DEC-255, P-31, decisión de Ortega).
- **Sin ficha y sin trabajo A:** los pendientes de servidor A del plan de reparto del 22-dic ya están hechos o en PR (P-01, P-16, P-20 a P-26, P-29, P-33 a P-35, P-37, P-39). Lo que queda es B/C: P-03, P-04, P-10, P-11, P-12 (la restauración desde el central sí sigue: R6 a R9), P-13 (resuelto por DEC-299), P-17, P-18 (unificar por RFC, decisión), P-19, P-27, P-28, P-30, P-31, P-32, P-36 y P-41.

**Fichas escritas el 2026-12-26 (planificador; disjuntas entre sí y con los PR abiertos; pruebas pesadas en GitHub, DEC-298).**

*Carril VPS (servidor; integraciones en GitHub; cada una en su rama y worktree; el VPS no compila de más):*
| Orden | Ficha | Tipo | Programa | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-854 tipos `movil` y `tableta`, activación por .p12 (seguridad; Opus; revisor Sonnet + Opus; base `integra/autorizacion-fase1`; migración de `syn`) | compleja | VPS Opus | puerta cumplida (iPhone pasa; Android aceptada sin ejecutar, DEC-322); publicar su contrato primero | **lanzable YA** |
| 2 | IT-912 restauración R6: `AplicacionDeLaRecuperacion` y `aplicar-recuperacion`, salto de 100 folios (DEC-308) (Sonnet; Sonnet + Opus; M1 a M6) | compleja | VPS Sonnet | PR 679 (IT-831, R1) fusionado; el contrato `IRestauradorDeEvento` puede empezar antes | lanzable al fusionar 679 |
| 3 | IT-805 portal: mis factores (seguridad; Sonnet; Sonnet + Opus; M1 a M7) | compleja | VPS Sonnet | PR 661 (IT-804) fusionado (puede apilarse sobre su rama) | lanzable al fusionar 661 |
| 4 | IT-858 reasignar un equipo a otra sucursal con la misma huella (seguridad y sincronización; Opus; Sonnet + Opus) | compleja | VPS Opus | PR 716 y 669 fusionados | en cola — **FUSIONADA (PR 769)** |
| 5 | IT-914 restauración R8: restauradores de VEN, POS, INV, CAT y TER (dinero e inventario; Sonnet; Sonnet + Opus; M1 a M7) | compleja | VPS Sonnet | IT-912, PR 685, 748 y 677 fusionados | en cola |

*Carril local (agentes de la Mac; en paralelo con el VPS; tope por medición: carga ≤6 y ≥2 GB libres):*
| Orden | Ficha | Tipo | Programa | Depende de | Estado |
|---|---|---|---|---|---|
| 1 | IT-911 menores de IT-896 en el semáforo local (`set +x`, borrado de bases `pl_*` recientes, ficha de IT-891) (simple; sin revisor) | simple | local Haiku | — | **lanzable YA** |
| 2 | IT-861 Mac: `autorizar-equipo.sh` con Secure Enclave o llavero (parte A guion y guía; parte B migración de `proteccion`) (seguridad; revisor Sonnet + Opus) | compleja | local programador-1, Opus | parte A ninguna; parte B tras IT-854 | **lanzable YA (parte A)** |
| 3 | IT-855 pantalla `/autorizar-equipo` para teléfonos (tokens y componentes del diseño nuevo; paquete inicial +1 kB como máximo) | compleja | local programador-2, Sonnet | contrato de IT-854 (primer commit del VPS) | lanzable al publicarse el contrato |
| 4 | IT-915 portal: pantallas «Invitaciones» (listar y cancelar) y «Mis factores» contra los contratos fijos de IT-804 e IT-805 (seguridad en pantalla; Sonnet; Sonnet + Opus; M1 a M6) | compleja | local programador-2, Sonnet | contratos fijos; se fusiona tras IT-804 e IT-805 | **lanzable YA** (en paralelo con IT-855 solo si son agentes distintos: comparten `app.routes.ts`? no; archivos disjuntos) |
| 5 | IT-913 restauración R7: restauradores de COM, FIN, CRM y TAL, sin FIS (DEC-310) (dinero; Sonnet; Sonnet + Opus en FIN; M1 a M6) | compleja | local programador-1, Sonnet | IT-912 fusionada | en cola |

**Por escribir al lanzar la siguiente:** R9 (prueba de extremo a extremo y de 72 h, `RestauracionDeExtremoAExtremoPruebas.cs`; VPS en la CI; tras IT-913 e IT-914); IT-856 (guía de móviles) cuando Ortega aporte las capturas.
**Fuera de la cola (no entran):** FIS real (DEC-310), respaldo local B0 a B7 (DEC-309), IT-859 y IT-860 (puertas), IT-781 (DEC-255), emergencia pasos 4 a 7 y consolidado (V2 y B), lo marcado «NO lanzar» sin su puerta, todo lo que decida negocio o necesite datos reales.

**Carril de claude duet (2026-12-26, coordinador):** (1) IT-916 estilos fuera de `tokens.css` (código; sigue a IT-910, PR 762) — lanzable YA; (2) IT-873 pasada final del rediseño sobre `main` (verificación, sin código) — lanzable YA; (3) IT-855 pantalla `/autorizar-equipo` para teléfonos (reasignada de programador-2 a duet) — arranca cuando IT-854 publique su contrato. IT-915 sigue con el programador local.

**Fichas adicionales (planificador, 2026-12-26; segunda tanda, orden de máxima capacidad; archivos comprobados con `gh pr list --json files` y `docs/estado.md`).**
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-919 teclado completo en Ventas y Caja (`ventas/teclado.spec.ts` nuevo; M1 a M5) | local | compleja (solo prueba de pantalla; dinero) | programador-2, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-920 prueba con vector propio de `MarcaDelPortal.Derivar` (`Pruebas/Unitarias/Core/MarcaDelPortalPruebas.cs` nuevo; M1 a M5) | local | compleja acotada (seguridad) | local, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-921 `con-mysql-pruebas.sh` y `mysql-pruebas.sh` sin eco con `bash -x` (+ prueba nueva) | local | simple | local, Haiku; sin revisor | **lanzable YA** |
| IT-924 menores de IT-861 A en `autorizar-equipo.sh` (limpiar por dirección, confianza preexistente, política de Chrome) | local | compleja (seguridad) | local, Sonnet; revisor Sonnet | tras fusionar el PR 765 (si 765 sigue en ciclo, se absorbe) |
| IT-922 forma de respuesta del servidor contra los «Contrato» de IT-804 e IT-805 que usa IT-915 (`PortalFormaDeRespuestaPruebas.cs` nuevo; M1 a M5) | VPS | compleja (seguridad) | VPS, Sonnet; revisor Sonnet | tras fusionar 661 e IT-805 (puede apilarse) |
| IT-923 la Mac en la CI y en el paquete (`instalador.yml`, `empaquetar.sh`, enlace en `autorizar-equipos.md`; base integra) | VPS | compleja | VPS, Sonnet; revisor Sonnet | tras fusionar el PR 765 en integra |

Nota: no se halló, tras buscar, otro hueco de servidor en Sincronización, POS o Core.Contratos que no choque con IT-854, IT-858, IT-861 B, IT-912 o IT-916; no se inventó uno. El VPS queda con IT-854, IT-805, IT-852 B, IT-912, IT-917, IT-918 y IT-914 como trabajo inmediato; IT-922 e IT-923 son su relevo.

**Fichas de siguientes pasos E1, E2 y cierre de módulos (planificador, 2026-12-26; numeradas desde IT-950 para no chocar con IT-919 a IT-924; respaldadas por especificaciones Aprobadas; archivos comprobados con `gh pr list --json files` y `docs/estado.md`; disjuntas entre sí y con todos los PR abiertos).** Cotejo: faltan `teclado.spec.ts` en Reportes, Avisos y Administración (Ventas es IT-919); no hay prueba de volumen de por pagar ni del estado de cuenta del proveedor; el guion de demo E2 está desactualizado; el catálogo de la API no se coteja contra las rutas; las auditorías de dinero e inventario son del 4-dic. Unidades pesadas (FR-AUT-012) no tiene especificación con datos: ficha de escribirla, no de programar.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-950 teclado en Reportes y Avisos (`reportes/teclado.spec.ts`, `avisos/teclado.spec.ts`; M1 a M4) | local | compleja acotada | programador-2, Sonnet; revisor Haiku | **lanzable YA** |
| IT-951 teclado en Administración: usuarios, roles, PCs y licencia (`administracion/teclado.spec.ts`; seguridad; M1 a M5) | local | compleja | programador-2 (otro agente o tras IT-950), Sonnet; revisor Sonnet | **lanzable YA** |
| IT-952 volumen de FIN por pagar, pagos, saldo a favor y estado de cuenta del proveedor (`Integracion/Finanzas/VolumenDePorPagarPruebas.cs`; dinero; M1 a M4) | VPS | compleja (solo pruebas) | VPS, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-953 guion de demo E2 al día (`docs/aceptacion/guion-demo-e2.md`) | local | simple | Haiku; sin revisor | **lanzable YA** |
| IT-955 revisión de módulo de inventario sobre `main` (acta; INV, COM, surtido de TAL) | local | revisión sin código | revisor Sonnet (Opus si hay gravedad alta) | **lanzable YA** |
| IT-956 cotejo de rutas contra `catalogo-api.md` (documento) | local | simple | Haiku; sin revisor | **lanzable YA** |
| IT-957 enmienda de SPEC-AUT-001 para unidades pesadas (solo especificación; la aprueba Ortega) | local | documentación | Opus | **lanzable YA** (no programa) |
| IT-954 revisión de módulo de dinero sobre `main` (VEN, POS, FIN; acta) | local | revisión sin código | revisor Fable (una por módulo, DEC-150) | tras fusionar PR 666, 671, 685 y 690 |

Reservas (todas disjuntas): IT-950 `app/reportes/teclado.spec.ts` y `app/avisos/teclado.spec.ts`; IT-951 `app/administracion/teclado.spec.ts`; IT-952 `Pruebas/Integracion/Finanzas/VolumenDePorPagarPruebas.cs`; IT-953 `docs/aceptacion/guion-demo-e2.md`; IT-954 `docs/aceptacion/AUDITORIA-dinero-main-2026-12-26.md`; IT-955 `docs/aceptacion/AUDITORIA-inventario-main-2026-12-26.md`; IT-956 `refaccionarias-platform/docs/04-architecture/catalogo-api.md`; IT-957 `docs/propuestas/enmienda-spec-aut-001-unidades-pesadas.md`; más cada ficha.

**Fichas de los siguientes pasos de la autenticación por equipo y del instalador (planificador, 2026-12-26; tercera tanda; IT-930 a IT-937; archivos comprobados con `gh pr list --json files` y `docs/estado.md`).** Para después de la primera entrega (DEC-319/323); todas con archivos nuevos y sin choque con PR abiertos.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-930 puertas del instalador (DEC-323) comprobadas por un comando (`docs/herramientas/puertas-instalador.sh`, solo lectura) | local | simple | local, Haiku; sin revisor | **lanzable YA** |
| IT-931 pruebas de humo después de instalar (Linux y Windows; `instalador/pruebas/humo-posinstalacion.*`; M1 a M4) | local | compleja (instalador, canal) | local programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-932 actualizar desde la versión anterior: prueba de ida y vuelta y guion (`probar-actualizar-desde-anterior-linux.sh`, `docs/guias/actualizar-sucursal.md`) | local | compleja (datos y migraciones) | local programador-1, Sonnet; revisor Sonnet | **lanzable YA** (tras IT-931 si es el mismo agente) |
| IT-933 guion de aceptación de Ortega de la primera entrega (`docs/aceptacion/guion-ortega-primera-entrega.md`) | local | simple (documento) | local, Haiku; lo acepta Ortega | **lanzable YA** (borrador; se cierra con IT-930) |
| IT-935 especificación de la emergencia por huella: solicitud de cambio SC-037 (ADR-015 p.6 y SPEC-SYN-005 §7; confirmado: ADR-015 Aceptado y SPEC-SYN-005 Aprobada, DEC-243) | local | documentación (seguridad) | local, Sonnet; revisor Sonnet; aprueba Ortega | **lanzable YA**; IT-859 espera a SC-037 aprobada |
| IT-934 medición del arranque y de la petición con TLS por huella (sin inventar umbral) | local | compleja (rendimiento del canal) | local programador-1, Sonnet; revisor Sonnet | al integrar la fase 1 (guion escribible antes) |
| IT-936 puerta de IT-860: conteo de equipos con método `navegador`, guía de migración y acta (solo lectura) | local | compleja (seguridad) | local programador-1, Sonnet; revisor Sonnet | al integrar la fase 1 |
| IT-937 confirmaciones de la fase 2 con aparatos reales (Android DEC-322, iPhone a 8 días, Mac M2/M6/M8, Linux 10) | local | simple (documento) | local, Haiku | tras fusionar IT-854 (PR 766) |

Nota: IT-859 sigue «NO lanzar» hasta SC-037 aprobada; IT-860 hasta IT-936 + conteo 0 + aprobación escrita de Ortega. IT-931 e IT-932 no se enganchan a `instalador.yml` (lo reservan IT-923 y el PR 752): ficha posterior.

**Fichas de seguimiento, volumen y cobertura (planificador, 2026-12-26; cuarta tanda, IT-960 a IT-968; archivos comprobados con `gh pr list --json number,files` y `docs/estado.md`; disjuntas entre sí y con todos los PR abiertos).** Fuentes: reportes de IT-955, IT-956 e IT-919, y huecos de volumen y cobertura con especificación Aprobada (REP-002 §10, POS, CORE). No entran FIS real (DEC-310), respaldo local (DEC-309) ni lo que decida negocio. Duet: sin ficha nueva (sus tres siguen: IT-916, IT-873, IT-855).
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-960 `CompensarAsync` valida el par tipo original / compensación (`ContratosEnProceso.cs`; inventario; M1 a M4) | local servidor | compleja | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-962 idempotencia de `resultado` del enlace y de emergencia del central: prueba y justificación (`RutasDelEnlace.cs`, `RutasDeEmergenciaCentral.cs`; seguridad; M1 a M4) | VPS | compleja | VPS, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-965 volumen de reportes de V1: compras, por pagar con antigüedad y traspasos (`Integracion/Reportes/VolumenDeReportesDeV1Pruebas.cs`; M1 a M5) | VPS | compleja (solo pruebas) | VPS, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-963 `esperarMs(300)` por `vi.waitFor` en cuatro specs de devolución, cancelación, anticipos y abonos | local pantallas | compleja acotada (solo pruebas) | programador-2, Sonnet; revisor Haiku | **lanzable YA** |
| IT-964 teclado de cobro, aplicar anticipo y anticipo recibido (`ventas/teclado-cobro.spec.ts` nuevo; dinero; M1 a M5) | local pantallas | compleja | programador-2, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-966 teclado en inicio de sesión, cambio de contraseña y activación de PC (3 `teclado.spec.ts` nuevos; seguridad; M1 a M5) | local pantallas | compleja | programador-2, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-967 revisión de módulo CRM, REP y TAL sobre `main` (acta nueva; M1 a M6 por probar) | local | revisión sin código | revisor Sonnet (Opus si hay gravedad alta) | **lanzable YA** |
| IT-961 `AplicadorDeInventarios` lee el movimiento por id con alcance en el SQL (inventario; M1 a M4) | VPS | compleja | VPS, Sonnet; revisor Sonnet | tras fusionar el PR 748 |
| IT-968 VEN comprueba con INV el consumo de TAL al crear un documento por origen (contrato nuevo; inventario y dinero; M1 a M4) | local servidor | compleja | programador-1, Sonnet; revisor Sonnet + Opus | tras IT-960, IT-914 y los PR 685, 690 y 748 |

Reservas (todas disjuntas): IT-960 `Inventarios.Aplicacion/ContratosEnProceso.cs` y `Pruebas/Integracion/Inventarios/CompensacionPorParDeTiposPruebas.cs`; IT-961 `Inventarios.Aplicacion/Sincronizacion/AplicadorDeInventarios.cs` y `Pruebas/Integracion/Inventarios/AplicadorDeInventariosAlcancePruebas.cs`; IT-962 `Sincronizacion.Api/RutasDelEnlace.cs`, `RutasDeEmergenciaCentral.cs` y `Pruebas/Integracion/Sincronizacion/Central/IdempotenciaDelEnlaceYEmergenciaPruebas.cs`; IT-963 `aplicacion/src/app/ventas/{devolucion-panel,cancelar-devolver,anticipos-en-paneles}.spec.ts` y `credito/abonos.spec.ts`; IT-964 `ventas/teclado-cobro.spec.ts`; IT-965 `Pruebas/Integracion/Reportes/VolumenDeReportesDeV1Pruebas.cs`; IT-966 `inicio-sesion/teclado.spec.ts`, `cambio-contrasena/teclado.spec.ts`, `activar-pc/teclado.spec.ts`; IT-967 `docs/aceptacion/AUDITORIA-crm-rep-tal-main-2026-12-26.md`; IT-968 archivos de VEN, contrato de INV y `ContratosEnProceso.cs` (después de IT-960). Seguimientos que **no** reciben ficha: IT-958 (ya existe); IT-956 punto 3 (permisos «del caso de uso»: lo cubre IT-967 en la parte de REP/CRM/TAL; el resto, ficha propia cuando se fusione el PR 776). Volumen de aplicaciones y referencias cruzadas: ya cubierto por IT-672 (`VolumenDeAplicacionesYReferenciasPruebas`, 50,000 y 20,000); no se repite.

- **IT-931 (PR 786), pendiente de Windows (coordinador, 2026-12-26):** el `.sh` de Linux está probado; el `.ps1` y `probar-humo-windows.ps1` NO se han ejecutado nunca (la Mac no tiene pwsh). Se fusionan sin enlazarse a ningún flujo; la evidencia de Windows se obtiene en la corrida manual del flujo `instalador` (DEC-323) y debe anotarse aquí: compila en 5.1 y 7, la prueba pasa, `Get-NetIPAddress` funciona. Si falla, ficha de corrección antes de usarlo en la guía de Ortega.

- **IT-932 (PR 789), sin ejecutar (coordinador, 2026-12-26):** la prueba `probar-actualizar-desde-anterior-linux.sh` solo pasó `bash -n` y shellcheck; requiere Linux, systemd y MySQL. **No se fusiona hasta tener una corrida real** (flujo `instalador` manual en Linux o ficha de enganche a CI, con `instalador.yml` en su reserva). Riesgos a vigilar en esa corrida: que `restaurar.sh` acepte un respaldo de N con el paquete N+1 y que los textos de rechazo coincidan con los de `probar-linux.sh`. Windows queda para ficha posterior. Entra a la puerta «flujo instalador a mano» de DEC-323 como evidencia opcional, no obligatoria.

**Quinta tanda de fichas (planificador, 2026-12-26; IT-970 a IT-977; archivos comprobados con `gh pr list --json number,files` y `docs/estado.md`; disjuntas entre sí y con los PR abiertos).** Fuentes: seguimientos del acta de IT-967 (O1, O2, O3 y sus 6 mutaciones), hallazgos de IT-966, IT-950 e IT-958, y las 9 mutaciones de IT-955. No entran FIS real (DEC-310), respaldo local (DEC-309) ni decisiones de negocio.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-970 consultas de TAL por id hijo con `empresa_id` y `sucursal_id` (O1; M1 a M5) | VPS o local servidor | compleja | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-971 el procesador de exportaciones no cruza empresas: prueba (A) y comentario (B) (O2; M1 a M3) | VPS | compleja (seguridad) | VPS, Sonnet; revisor Sonnet | **A lanzable YA**; B tras fusionar el PR 766 |
| IT-972 prueba de arquitectura: CRM sin SQL de tablas ajenas (O3; M1 a M5) | local | compleja acotada | local, Sonnet; revisor Haiku | **lanzable YA** |
| IT-973 `ui-campo` con `autocomplete` y foco tras 401/422 (hallazgo de IT-966; M1 a M4) | local pantallas | compleja (acceso) | programador-2, Sonnet; revisor Sonnet | en cola: tras fusionar el PR 782 |
| IT-974 «Mis exportaciones» vacía con acción (hallazgo de IT-950; M1 a M3) | local pantallas | compleja acotada | programador-2, Sonnet; revisor Haiku | en cola: tras fusionar el PR 788 |
| IT-975 limpiar `doblePeticionConocida` de `ventas/teclado.spec.ts` | local pantallas | simple | Haiku; sin revisor | en cola: tras fusionar el PR 787 |
| IT-976 barrido de las 9 mutaciones de inventario de IT-955 con la CI | local | revisión sin código | revisor Sonnet | **lanzable YA** (carga baja; máximo 2 corridas de GitHub) |
| IT-977 barrido de las 6 mutaciones de CRM, REP y TAL de IT-967 con la CI | local | revisión sin código | revisor Sonnet | **lanzable YA**, después de IT-976 si es el mismo agente |

Reservas (disjuntas): IT-970 cinco `.cs` de `Taller.Aplicacion` (`AsignarOrden`, `EditarOrden`, `AlcanceDelTecnico`, `SurtirRefacciones.Reingreso`, `DocumentosPorSeguirDeTaller`) y `Pruebas/Integracion/Taller/AlcanceEnConsultasHijoPruebas.cs`; IT-971 `Pruebas/Integracion/Reportes/ProcesadorSinCruzarEmpresasPruebas.cs` (B: `Exportaciones.cs` y `ProcesarExportaciones.cs`, tras 766); IT-972 `Pruebas/Arquitectura/FronterasDeCrmPruebas.cs`; IT-973 `bibliotecas/ui/campo/*` y las pantallas de inicio de sesión y cambio de contraseña; IT-974 `reportes/exportaciones-panel.{ts,spec.ts}`; IT-975 `ventas/teclado.spec.ts`; IT-976 y IT-977 solo actas en `docs/aceptacion/`. Para duet: IT-973 toca `bibliotecas/ui/campo`; avisar a IT-873 si sigue abierta.
**Pregunta de diseño para Ortega (no es ficha):** en «aplicar anticipo», ¿qué botón va primero (Aplicar o Cancelar) y cuál es el predeterminado con Enter? Hoy lo hereda el diálogo; es lo que ve el cajero y toca dinero.

**Sexta tanda de fichas (planificador, 2026-12-26; IT-980 a IT-985; archivos comprobados con `gh pr list --json number,files` y `docs/estado.md`; disjuntas entre sí y con los PR abiertos).** Fuentes: hueco de la suite de IT-963 (`void this.alResolver`), hallazgo de IT-951 (orden de Tab de licencia), hallazgos 1, 3 y 4 de IT-956, discrepancias abiertas de `estado-por-modulo.md` y CP de especificaciones Aprobadas sin literal en el código. No entran FIS real (DEC-310), respaldo local (DEC-309), decisiones de negocio ni nada de duet. Sin ficha nueva: INV de IT-955 (hallazgos 1 a 3 ya en IT-961, IT-960 e IT-968; el 4 es informativo; las 9 mutaciones, IT-976); seguimientos del semáforo (cerrados por IT-911); fiscal.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-980 prueba que mata `void this.alResolver(...)` en el panel de devolución (`ventas/devolucion-panel-resolucion.spec.ts` nuevo; dinero; M1 a M3) | local pantallas | compleja (solo prueba) | programador-2, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-981 «Cancelar» antes de «Confirmar e instalar» en la licencia y fuera `envioAntesDeCancelarConocido` (`administracion/licencia/*`, `administracion/teclado.spec.ts`; M1 a M3) | local pantallas | compleja acotada | programador-2, Sonnet; revisor Haiku | **lanzable YA** |
| IT-982 cotejo de permisos «del caso de uso» y conteo 533/534 en `catalogo-api.md` | local | simple (documento) | Haiku; sin revisor | **lanzable YA** |
| IT-983 segundo cotejo completo de `permisos.md` contra el código (acta) | local | revisión sin código (seguridad) | revisor Sonnet (Opus si gravedad alta) | **lanzable YA** |
| IT-984 recotejo de `pendientes-por-construir.md` y limpieza de `estado-por-modulo.md` | local | simple (documento) | Haiku; sin revisor | **lanzable YA** |
| IT-985 CP de especificaciones Aprobadas sin literal en el código, contra la matriz (acta) | local | revisión sin código | revisor Sonnet | **lanzable YA** |

Reservas (disjuntas): IT-980 `aplicacion/src/app/ventas/devolucion-panel-resolucion.spec.ts`; IT-981 `aplicacion/src/app/administracion/{licencia/licencia.ts,licencia/licencia.spec.ts,teclado.spec.ts}`; IT-982 `refaccionarias-platform/docs/04-architecture/catalogo-api.md`; IT-983 `docs/aceptacion/COTEJO-permisos-2026-12-26.md`; IT-984 `docs/pendientes-por-construir.md` y `docs/estado-por-modulo.md`; IT-985 `docs/aceptacion/COBERTURA-CP-2026-12-26.md`. IT-980 y el PR 791 (IT-963) no comparten archivo; IT-981 no choca con IT-973 (`bibliotecas/ui/campo`).

**Séptima tanda de fichas (planificador, 2026-12-26; IT-986 a IT-993; archivos comprobados con `gh pr list --json number,files` y `docs/estado.md`; disjuntas entre sí y con los PR abiertos).** Fuentes: actas de IT-985 (cobertura de CP, PR 796) e IT-983 (cotejo de `permisos.md`, PR 803), discrepancia D1 de IT-982 (PR 800) y rutas de TAL sin cotejar. Además, se quitó la M3 (equivalente) de IT-980. No entran FIS real (DEC-310), respaldo local (DEC-309), duet (IT-873/916/855) ni los PR de VPS abiertos. Sin ficha: D2 y D3 de IT-982 (el código ya exige `ven.venta.crear`; solo se corrigió el catálogo); CP-TAL-52 (citas, OC-21 sin decisión); CP-CAT-52 (ya corre cada semana en `volumen.yml`; lo anota IT-992); volumen (ya cubierto por IT-952, IT-965 y las pruebas de volumen existentes).
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-986 permisos de `POST/DELETE /ter/terceros/{id}/roles` (D1; M1 a M5) | local servidor | compleja (seguridad) | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-987 recomendación abierta fuera del presupuesto obligatorio (CP-TAL-55; dinero; M1 a M3) | local servidor | compleja (solo prueba) | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-988 alta de unidad desde la recepción del taller (CP-TAL-50; `recepcion.spec.ts`; M1 a M3) | local pantallas | compleja acotada | programador-2, Sonnet; revisor Haiku | **lanzable YA** |
| IT-989 unidad sin placa ni serie (CP-AUT-53; spec Aprobada; M1 a M3) | local servidor | compleja (solo prueba) | programador-1, Sonnet; revisor Sonnet | **lanzable YA** (si el código no la admite, se detiene y reporta) |
| IT-990 cotejo de las rutas de TAL sin cotejar (acta) | local | revisión sin código (seguridad) | revisor Sonnet (Opus si gravedad alta) | **lanzable YA** |
| IT-991 `permisos.md`: 11 filas faltantes y 2 permisos sin código marcados | local | simple (documento) | Haiku; sin revisor | tras fusionar el PR 803 |
| IT-992 matriz de trazabilidad y SPEC-AUT-001 (una línea) según el acta de cobertura | local | simple (documento) | Haiku; sin revisor | tras fusionar el PR 796 |
| IT-993 H-1 y H-2 del Administrador de empresa y cuatro permisos que la matriz da y el código no | — | decisión de negocio | por decidir | **NO lanzar: espera a Ortega** |

Reservas (disjuntas): IT-986 `Pruebas/Integracion/Terceros/RolesDeTerceroPruebas.cs`; IT-987 `Pruebas/Integracion/Taller/PresupuestoBorradorPruebas.cs`; IT-988 `aplicacion/src/app/taller/recepcion.spec.ts`; IT-989 `Pruebas/Integracion/Automotriz/NavegacionYUnidadPruebas.cs`; IT-990 `docs/aceptacion/COTEJO-rutas-tal-2026-12-26.md`; IT-991 `refaccionarias-platform/docs/02-requirements/permisos.md`; IT-992 `refaccionarias-platform/docs/09-testing/matriz-trazabilidad.md` y una línea de `SPEC-AUT-001`; IT-993 ninguna. Un solo programador-1 hace IT-986, IT-987 e IT-989 en serie (comparten carril de servidor, no archivos). **Pregunta de Ortega pendiente (IT-993):** ¿el Administrador de empresa opera caja, inventario, fiscal y taller o solo configura? Recomendación: decidir por grupo.

**Tablero de asientos (2026-12-27, DEC-328; coordinador).** Un solo escritor por checkout, rama y archivos; nunca el mismo archivo, módulo o migración en dos asientos a la vez (reservas en `docs/estado.md`).

- **Mac, coordinador y agentes locales:** integración a `main`, revisores y fusiones; servidor con `semaforo-local.sh` (DEC-327). Plan Max compartido.
- **VPS** (`canal-vps`): servidor y pruebas; integración en GitHub (DEC-298). Su propia suscripción o llave, según su AMBIENTE.
- **duet** (`canal-duet`): pantallas, instalador y recorridos; CI en GitHub.
- **lab-refax** (`canal-lab-refax`, DEC-324): Linux, valida en local con Docker (DEC-325). Plan Max compartido.
- **win-claude** (`canal-win-claude`, DEC-328, NUEVO): PC Windows, Claude Code CLI 2.1.358, modelo Sonnet 5.6 con sesión Claude Max (verificado en pantalla por Ortega), checkout `C:\Users\<usuario>\CRM-Refaccionaria` (solo coordinación en `main`; el código va en su propia rama y worktree). Plan Max compartido con Mac y lab-refax. Estado: registrado, sin latido todavía; **no recibe trabajo hasta su primer latido y la aprobación de Ortega**.
- **OpenCode en Windows** (`canal-opencode`): **sin trabajo hasta que Ortega lo indique** (DEC-332); no se lista como pendiente en ninguna cola. Créditos API de Max (USD 100 al mes, Sonnet 5.5 y Haiku 5.5), su propio worktree y rama; push bloqueado: Ortega revisa el diff y hace el push.
- **Claude Desktop en Windows:** no es asiento de programación; sin fichas de código.

Docker en Windows: instalado, **no se asume en marcha**; la ficha que lo necesite pide verificarlo antes.

**Carril de win-claude (2026-12-27, DEC-328; PROPUESTA pendiente de aprobación de Ortega, nada lanzado):**
1. **W-0 (ficha de latido, solo lectura):** `git pull` y rama limpia sin tocar `main`; escribir en `de-win-claude.md` la sección AMBIENTE (SO, .NET 10, Node, Python, Docker: ¿corre?, `gh` autenticado, espacio) y el latido con asiento, rama y commit, estado limpio o con cambios, tarea en curso, uso de sesión y semanal de Max (`/usage`), bloqueos y siguiente paso.
2. **W-1 APROBADA por Ortega (2026-12-27): IT-1009** (orden ajena en el surtido de refacciones de TAL; solo pruebas; compleja por seguridad; Sonnet; bolsa Max compartido). Se **reasigna desde lab-refax**, que aún no la ha tomado (conserva IT-995 e IT-1008). Rama `iter/IT-1009-orden-ajena-surtido`, worktree `C:\Users\<usuario>\wt\IT-1009`, archivo permitido `Pruebas/Integracion/Taller/OrdenAjenaEnSurtidoDeRefaccionesPruebas.cs` más el reporte en `docs/iteraciones/IT-1009.md`. Pruebas: compilar con `-warnaserror`, `dotnet format --verify-no-changes` y unitarias en local; la integración filtrada en GitHub (DEC-298; Docker de Windows solo si W-0 lo confirma y Ortega lo autoriza). Entrega: PR en borrador, diff revisado, mutaciones según la ficha.
4. Arranque suave por el límite compartido: un solo agente en Windows y no más de dos asientos con Claude en paralelo hasta que Ortega confirme el uso con `/usage`.

**Carril de lab-refax (2026-12-26, DEC-324; coordinador):** ambiente nuevo y coordinado como VPS y duet por `canal-lab-refax`. Asignado: IT-987 (CP-TAL-55) e IT-989 (CP-AUT-53), ambas lanzables y sin choque de reservas, y IT-991 por adelantado (espera el PR 803). Hasta que declare su AMBIENTE no se le da nada que exija una herramienta que no se sepa que tiene; mientras tanto, esas fichas **no** las lanza el coordinador local (una ficha, un programador). Regla de reparto: al recibir su primer latido, el coordinador completa la cola con fichas escritas por adelantado y mantiene al menos 2 por delante.

**Octava tanda de fichas (planificador, 2026-12-26; IT-994 a IT-999; archivos comprobados con `gh pr list --state open --json number,files` y `docs/estado.md`; disjuntas entre sí y con los PR abiertos).** Fuentes: hallazgos H-1 a H-3 de IT-990 (acta del PR 805), hueco de la ruta `GET /ter/terceros/{id}/duplicados` (sin prueba; `git grep "/duplicados"`), aislamiento de `/pos/ventas-espera` (sin prueba de otra sucursal ni otra empresa), `ModuloNoAdmitido` sin spec propio y los 56 casos PS de `pruebas-seguridad.md`, que la matriz casi no mapea (solo PS-01, 03, 04 y 05). No entran FIS real (DEC-310), respaldo local (DEC-309), H-1/H-2 de permisos (IT-993), duet (IT-873/916/855), los PR de VPS (716, 766, 768, 793, 801, 778, 783, 777, 769, 765) ni el instalador. **Búsqueda de huecos de volumen, pantallas y aislamiento:** casi todo ya tiene prueba (volumen en todos los módulos con NFR-REN-01 a 06; pantallas cubiertas por su padre); por eso la tanda es de 6 y no de 8: no se inventaron fichas sin evidencia. Sin ficha: H-4 del cotejo (decisión de Ortega, con IT-993).
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-994 `GET /ter/terceros/{id}/duplicados`: empresa, permiso y exclusión del propio (M1 a M3) | `lab-refax` o local servidor | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-995 aislamiento de `/pos/ventas-espera` por sucursal y empresa (M1 a M3) | `lab-refax` o local servidor | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-996 specs de `ModuloNoAdmitido` y axe de `PantallaPendiente` | local pantallas | simple | programador-2, Haiku; sin revisor | **lanzable YA** |
| IT-997 `catalogo-api.md`: H-1 a H-3 de TAL | local | simple (documento) | Haiku; sin revisor | tras fusionar el PR 809 (IT-918, borrador, mismo archivo) |
| IT-998 cobertura de PS-01 a PS-29 contra las pruebas (acta) | `lab-refax` o local | revisión sin código (seguridad) | revisor Sonnet (Opus si hueco alto) | **lanzable YA** |
| IT-999 cobertura de PS-30 a PS-56 contra las pruebas (acta) | `lab-refax` o local | revisión sin código (seguridad) | revisor Sonnet (Opus si hueco alto) | **lanzable YA** |

Reservas (disjuntas): IT-994 `Pruebas/Integracion/Terceros/DuplicadosDeUnTerceroPruebas.cs` (nuevo); IT-995 `Pruebas/Integracion/Caja/VentaEnEsperaAlcancePruebas.cs` (nuevo); IT-996 `aplicacion/src/app/modulo-no-admitido/modulo-no-admitido.spec.ts` (nuevo) y `aplicacion/src/app/pantalla-pendiente/pantalla-pendiente.spec.ts`; IT-997 `refaccionarias-platform/docs/04-architecture/catalogo-api.md` (tras PR 809); IT-998 `docs/aceptacion/COBERTURA-PS-01-29-2026-12-26.md` (nuevo); IT-999 `docs/aceptacion/COBERTURA-PS-30-56-2026-12-26.md` (nuevo). IT-994 e IT-995 comparten carril de servidor, no archivos. Sugerencia de reparto para `lab-refax` (4 núcleos, 9 GB; una compleja de servidor a la vez): IT-994 y después IT-995, más IT-998 e IT-999 (solo lectura); IT-996 a un programador local de pantallas. IT-989 e IT-987 de la tanda anterior siguen asignadas a `lab-refax` por DEC-324.

**Asignación de la octava tanda (coordinador, 2026-12-27):** IT-994 e IT-995 van a lab-refax (T-4, T-5); IT-996 la corre un programador local de pantallas (Haiku); IT-998 e IT-999 las corren revisores locales; IT-997 espera a que se fusione el PR 809 (reserva de catalogo-api.md). IT-1000 (etiqueta de enclave) tras fusionar el PR 768.

**Novena tanda de fichas (planificador, 2026-12-26; IT-1001 a IT-1006; de las actas de IT-998 y IT-999, PR 816 y 817; archivos comprobados con `gh pr list --state open --json number,files` y `docs/estado.md`; disjuntas entre sí y con los PR abiertos; IT-1000 ya existe).** Sin FIS (DEC-310), sin duet ni reservas del VPS. Corrección al acta de IT-999: H-1 (PS-43) ya tenía pruebas de tipo falso y tamaño (`ArchivosYRespaldoPruebas.cs:109`); la ficha cubre solo el hueco real.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-1001 PS-43 en cargas de CORE: nombre con ruta, nombre físico, tope de petición, cuerpos límite (M1 a M5; Fiscal fuera, DEC-310) | `lab-refax` o local servidor | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | **lanzable YA** |
| IT-1002 PS-39 acceso directo al archivo de la orden en las 8 entidades de TAL (parte A; M1 a M4) | `lab-refax` o local servidor | compleja (seguridad) | programador-1, Sonnet; revisor Sonnet + Opus | **parte A lanzable; parte B bloqueada por D-1** |
| IT-1003 PS-30 la cuenta de operar no actualiza ni borra `tal_autorizacion` y afines (M1 a M3) | `lab-refax` o local servidor (MySQL) | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | **lanzable YA** |
| IT-1004 PS-12 venta y cobro de POS con cliente, concepto, almacén, cotización, unidad y documento de OTRA empresa (dinero + aislamiento; M1 a M4) | `lab-refax` o local servidor (MySQL) | compleja (dinero, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus (Fable por módulo de dinero) | **lanzable YA** (si el código no rechaza: defecto, se detiene y pide decisión) |
| IT-1005 PS-11 `empresaId`/`sucursalId` en el cuerpo de VEN, POS, INV, COM y FIN (M1 a M3) | `lab-refax` o local servidor | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | **lanzable YA** |
| IT-1006 rutas `{id}` de TAL y AUT sin prueba de ajeno: lista exacta (acta; NO programación) | `lab-refax` o local | revisión sin código (seguridad) | revisor Sonnet (Opus si hueco alto) | **lanzable YA** |

Reservas (todas archivos nuevos): IT-1001 `Pruebas/Integracion/Transversales/CargasDeArchivosHostilesPruebas.cs`; IT-1002 `Pruebas/Integracion/Taller/AccesoDirectoAlArchivoDeOrdenPruebas.cs`; IT-1003 `Pruebas/Integracion/Datos/AutorizacionDelClienteSoloInsercionPruebas.cs` y `Pruebas/Arquitectura/AutorizacionDelClienteDeclaracionPruebas.cs`; IT-1004 `Pruebas/Integracion/Caja/VentaYCobroConIdentificadoresAjenosPruebas.cs` (PR 690 toca otros archivos de Caja y Ventas); IT-1005 `Pruebas/Integracion/Transversales/EmpresaYSucursalEnElCuerpoPruebas.cs`; IT-1006 `docs/aceptacion/COBERTURA-RUTAS-ID-TAL-AUT-2026-12-26.md`.
**Decisiones y preguntas de esta tanda:** **D-1 (PS-39, contradicción, no resuelta):** `pruebas-seguridad.md:69` dice 404 «sin permiso sobre la orden»; el código y `ArchivosDeHallazgoPruebas.cs:49` dan 403 sin el código de permiso y 404 con la orden no visible (SPEC-TAL-001:438 y :472 respaldan el 404 solo para orden ajena). Opción (a) aclarar PS-39 (documento) o (b) 404 también sin permiso (cambia `Archivos.cs` de CORE y es solicitud de cambio). **PS-33 (cadena movimiento, pago, comprobante, documento, usuario, terminal): sin ficha**; el acta no nombra tablas ni columnas de la cadena y primero hay que mapearla (propuesta: una ficha de revisión sin código que la levante). **PS-30 «autorización» en CORE (`core_autorizacion`)** cambia de estado por diseño: se cubre solo la del taller; ¿qué tabla quiere Ortega como «autorización del cliente» en CORE? **PS-50 (análisis estático, CodeQL u otro en la CI): pregunta de método para Ortega, sin ficha:** ¿se agrega, con qué herramienta y a qué costo de minutos de CI?

**Decisión D-1 de IT-1002 (coordinador, 2026-12-27, delegación DEC-265):** se elige (a). Sin el código de permiso, el acceso directo a un archivo de TAL da 403; con la orden ajena o no asignada da 404 (SPEC-TAL-001:438 y :472, y el código y la prueba actuales). No se cambia CORE ni se abre solicitud de cambio. Se aclara PS-39 solo en el documento (`pruebas-seguridad.md:69`) dentro de IT-1002 parte B, que pasa a lanzable tras la parte A. Reversible por Ortega si prefiere (b).

**Décima tanda de fichas (planificador, 2026-12-26; IT-1007 a IT-1011; del acta de IT-1006, PR 818; archivos comprobados con `gh pr list --state open --json number,files` y `docs/estado.md`; todos nuevos y disjuntos entre sí y con los PR abiertos, incluidos el PR 798/IT-970 y la reserva de IT-987).** Solo pruebas, sin FIS (DEC-310), sin duet ni reservas del VPS. Validación local con `semaforo-local.sh` (DEC-327; en lab-refax `probar.sh`, DEC-325) antes de la CI. Si un caso da 2xx con recurso ajeno, el programador se detiene y reporta defecto con `archivo:línea`.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-1007 orden ajena en `cobro-complementario`, `pasar-a-credito`, `entregar`, `reingresos`, `autorizaciones` POST y `clasificar-consumo` (M1 a M7) | `lab-refax` o local servidor | compleja (seguridad y dinero, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | **lanzable YA** |
| IT-1008 orden ajena en presupuesto y líneas: `presupuestos`, `lineas` POST/PUT/DELETE, `enviar`, `descartar`, `atender`, `cancelar` línea (M1 a M9) | `lab-refax` o local servidor | compleja (seguridad y dinero, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | **lanzable YA** — **FUSIONADA (PR 841)** |
| IT-1009 orden ajena en surtido: `solicitudes-surtido`, `entregas`, `devoluciones`, `ajustar-requerido`, `sustituir`, `completar-reservas` (M1 a M7) | `lab-refax` o local servidor | compleja (seguridad e inventario, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | **lanzable YA** — **FUSIONADA (PR 838)** |
| IT-1010 AUT: PUT `vinculos`, `numeros-alternos` y `unidades/{id}/vehiculo` con recurso de otra empresa (M1 a M5) | local servidor | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet | **lanzable YA** |
| IT-1011 TAL: orden de OTRA EMPRESA en las rutas de dinero (ligada a PS-10; M1 a M8) | `lab-refax` o local servidor | compleja (seguridad y dinero, solo prueba) | programador-1, Sonnet; revisor Sonnet + Opus | tras IT-1007 (misma técnica; revisar en el mismo paquete) |

Reservas (archivos nuevos): IT-1007 `Pruebas/Integracion/Taller/OrdenAjenaEnRutasDeDineroYCierrePruebas.cs`; IT-1008 `Pruebas/Integracion/Taller/OrdenAjenaEnPresupuestoYLineasPruebas.cs`; IT-1009 `Pruebas/Integracion/Taller/OrdenAjenaEnSurtidoDeRefaccionesPruebas.cs`; IT-1010 `Pruebas/Integracion/Automotriz/RecursosDeOtraEmpresaEnReferenciasYVehiculoPruebas.cs`; IT-1011 `Pruebas/Integracion/Taller/OrdenDeOtraEmpresaEnRutasDeDineroPruebas.cs`. Comparten carril de servidor, no archivos. Quedan sin ficha las prioridades 4 y 5 restantes del acta (actividades, hallazgos, listas y campos PUT, `retirar`, y las lecturas): media y baja, para una tanda posterior.

| IT-1012 TAL: `UltimoNumeroDeEventoAsync` único con alcance y alcance en los `MAX(numero)` de hallazgos y líneas (O de las revisiones de IT-970; M1 a M9) | local servidor o `lab-refax` | compleja (aislamiento y concurrencia) | programador-1, Sonnet; revisor Sonnet + Opus | **tras fusionar el PR 798**; reserva futura (Taller.Aplicacion/*), no registrada aún en `estado.md` — **FUSIONADA (PR 910)** |

**Fichas del acta de IT-977 (planificador, 2026-12-26; PR 819).** IT-971 A NO cubre M1 de IT-977 (su prueba es del procesador de fondo, no de `PorIdAsync` por HTTP); por eso IT-1013. Para IT-971 A, sin cambiar su reserva: incluir como aserción que debe morir la M1 de IT-977 (quitar `AND empresa_id = @e` en `Exportaciones.cs:40`) solo si IT-1013 no se fusiona antes; el coordinador la anota en `para-vps.md`.
| Ficha | Carril | Tipo | Programa / modelo | Estado |
|---|---|---|---|---|
| IT-1013 REP: exportación de otra empresa da 404 al consultar, descargar y cancelar (M1 a M3) | local servidor o `lab-refax` | compleja (seguridad, solo prueba) | programador-1, Sonnet; revisor Sonnet | **lanzable YA**; reserva `Pruebas/Integracion/Reportes/ExportacionDeOtraEmpresaPruebas.cs` (nuevo) |
| IT-1014 CI: `pruebas.yml` corre también `Pruebas/Arquitectura` (`backend.yml` ya la corre; N1) | local | simple | programador-2, Haiku; coordinador fusiona con CI verde | **lanzable YA**; reserva `.github/workflows/pruebas.yml` |


**Tanda de fichas del servidor (planificador, 2026-12-27; IT-1040 a IT-1047; huecos de volumen, idempotencia, mutaciones de dinero, migraciones y contratos; no incluye «recurso ajeno», que es de IT-1016 a IT-1023).** Cotejo contra `main`: hay volumen de importación de TER pero no de búsqueda; de INV, kárdex pero no conteos (`ConteosCortePruebas.cs:309` usa 200 líneas); de CORE, ninguno de bitácora (`accion` sin índice); `cuerpo_distinto` sin prueba en COM, VEN, FIS ni TAL; sin barrido de mutaciones de VEN, POS ni FIN; los guiones `core/0007`, `core/0009` y `syn/0004` reescriben datos sin prueba con base poblada. Las pruebas de volumen salen omitidas sin su variable `PLATAFORMA_VOLUMEN_*`: IT-1047 las agrega a `volumen.yml`.
| Ficha | Asiento sugerido | Clasificación | Dependencia |
|---|---|---|---|
| IT-1040 volumen de búsqueda y listas de TER (200,000 terceros; M1 a M5) | `lab-refax` (local con `PLATAFORMA_VOLUMEN_TER=1`) | compleja (solo prueba) | ninguna; primera en `lab-refax` |
| IT-1041 volumen de conteos y traspasos de INV (30,000 líneas; M1 a M6) | `lab-refax` | compleja (inventario, solo prueba) | tras IT-1040 (una compleja a la vez en `lab-refax`) |
| IT-1042 volumen de bitácora y autorizaciones de CORE (1,000,000 de filas; M1 a M5) | `lab-refax` | compleja (solo prueba) | tras IT-1041 |
| IT-1043 misma clave con otro cuerpo en rutas de dinero de COM, VEN, FIS y TAL (M1 a M4) | VPS (GitHub) o `lab-refax` | compleja (dinero, solo prueba) | ninguna; revisor Sonnet y Opus |
| IT-1044 barrido de 9 mutaciones de dinero de VEN, POS y FIN con la CI | VPS (revisor) | revisión sin código | tras IT-976 e IT-977 (carga de GitHub) |
| IT-1045 migraciones que reescriben datos con base poblada y repetición (core/0007, core/0009, syn/0004; M1 a M5) | `lab-refax` o VPS | compleja (solo prueba) | ninguna; no toca `ven/0018` (PR 690) |
| IT-1046 cotejo de permiso, idempotencia y errores de 174 rutas de COM, VEN, POS, FIN e INV (acta) | VPS (revisor) | revisión sin código | ninguna (anotar si cotejó contra PR 809 y 814 abiertos) |
| IT-1047 agregar las tres pruebas de volumen a la matriz de `volumen.yml` | VPS o local | simple (Haiku; coordinador fusiona con CI verde) | tras fusionar IT-1040, IT-1041 e IT-1042 |

Reservas (nuevas, disjuntas): ver `docs/estado.md` («Reservas de IT-1040 a IT-1047»). Necesita spec: ninguna; los tiempos de IT-1041 e IT-1042 no tienen NFR aprobado y se miden y proponen (decisión del coordinador).

**Tanda de fichas del carril duet (planificador, 2026-12-27; IT-1030 a IT-1036; fichas escritas, sin lanzar; archivos comprobados con `gh pr list --state open --json number,files` y `docs/estado.md`).**
| Ficha | Carril | Clasificación | Dependencia |
|---|---|---|---|
| IT-1030 pruebas de la paleta de comandos (Ctrl K): teclado, foco, aria, vacío | duet | compleja acotada (revisor Haiku) | ninguna |
| IT-1031 rutas de Reportes: bandera `rep`, permiso y reporte inexistente | duet | compleja acotada (revisor Haiku) | ninguna |
| IT-1032 textos en español de 4 códigos de error sin texto (P-19) | duet | simple (Haiku, sin revisor) | ninguna |
| IT-1033 foco visible del portal con `--focus` (hoy `--focus-ring`, inexistente) | duet | simple (Haiku, sin revisor) | ninguna; avisa choque con la regla nueva de IT-916 |
| IT-1034 accesibilidad de diálogos y paneles de Caja (axe, foco, Esc) | duet | compleja (dinero; revisor Sonnet) | ninguna |
| IT-1035 el recorrido `rediseno` enciende `fis` y recorre Fiscal | duet | compleja acotada (revisor Haiku) | cierre de IT-905 |
| IT-1036 el recorrido `rediseno` mira el tema oscuro (fondos claros, contraste) | duet | compleja acotada (revisor Haiku) | IT-1035 fusionada; cierre de IT-905 |

**Undécima tanda de fichas (planificador, 2026-12-27; IT-1016 a IT-1023; todas solo pruebas nuevas; fuentes: acta IT-1006, actas PS-01–29 y PS-30–56; sin FIS ni PS-50; archivos nuevos y disjuntos de todo PR abierto y reserva; fichas escritas, sin lanzar).**
| Ficha | Asiento sugerido | Clasificación | Dependencia |
|---|---|---|---|
| IT-1016 TAL orden ajena en escrituras de actividades (filas 21, 22, 24-27; empresa y sucursal; M1-M5) | `lab-refax` | compleja (seguridad) | tras fusionar PR 829 |
| IT-1017 TAL orden ajena en hallazgos GET/PUT/descartar y retiro de asignación (filas 10, 44, 46, 47) | `win-claude` | compleja (seguridad) | tras fusionar PR 829 |
| IT-1018 TAL orden ajena en lecturas con importes (filas 30, 32, 33, 36, 55-57) | `lab-refax` | compleja (seguridad e importes) | tras fusionar PR 829 |
| IT-1019 TAL listas de verificación y campos de recepción de otra empresa (filas 38-41) | VPS (CI) | compleja (seguridad) | ninguna |
| IT-1020 AUT lecturas de partes y ficha con recurso de otra empresa (filas 4, 5) | local (Mac) | compleja (seguridad) | ninguna |
| IT-1021 PS-33 cadena movimiento, pago y comprobante hasta documento, usuario y terminal (sin FIS) | `win-claude` o local | compleja (dinero e inventario) | ninguna — **FUSIONADA (PR 848)** |
| IT-1022 PS-29 refacción propuesta o rechazada por HTTP: 422 sin movimiento | local (Mac) | compleja (inventario) | ninguna (no choca con IT-1009) |
| IT-1023 PS-26 parámetro de calidad: el ejecutor aprueba apagado, no encendido | VPS (CI) | compleja (autorización; prioridad baja) | ninguna |

Reservas (archivos nuevos): ver `docs/estado.md`, línea «Reservas de IT-1016 a IT-1023».

## Orden por frente (coordinador, 2026-12-28; fichas IT-1066 a IT-1149; reservas en `docs/estado.md`, línea «Reservas de las fichas IT-1066 a IT-1149»; choques en «Choques detectados»)

Orden tomado de los canales `para-vps.md`, `para-duet.md`, `para-lab-refax.md` y `para-win-claude.md` y de las colas `cola-taller-encendido`, `cola-licencias-emision`, `cola-noche-infra` y `cola-noche-servidor` (2026-12-28). Donde el canal aún no asigna la ficha, va el frente sugerido por su cola (marcado «sugerido»). † = ficha todavía no en `main`. Sin ficha en ninguna rama, no listadas: IT-1080 (lab-refax) e IT-1119 (VPS); IT-1150 a IT-1169 (manual de usuario) están en el PR 894, aún no en `main`. Cada frente conserva al menos 2 fichas por delante.

**VPS (integración en GitHub, DEC-298; pantallas y servidor)**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| 1 | IT-1120 presupuesto por vehículo (AUT) y compatibilidad por línea | pantallas | — | lanzable ya |
| 2 | IT-1121 técnico y almacén por línea | pantallas | IT-1120; Q-1121-a/b | en cola |
| 3 | IT-1123 encender Taller (bandera compilada) | pantallas | IT-1120, 1121 y 1122 fusionadas | en cola |
| 4 | IT-1125 documentos: Taller encendido | documento | IT-1123 | en cola |
| 5 | IT-1090 lecturas de COM ajenas | pruebas servidor | — | en cola |
| 6 | IT-1092 lecturas de VEN ajenas (Opus) | pruebas servidor | — | en cola |
| 7 | IT-1094 POS por identificador (Opus) | pruebas servidor | — | en cola |
| 8 | IT-1096 opciones de filtros de REP | pruebas servidor | — | en cola |
| 9 | IT-1098 topes de cuerpo y 413 | pruebas servidor | — | en cola |
| 10 | IT-1081† `MAX(numero)` de TAL con alcance | pruebas servidor | tras IT-1090 a 1098 | ficha en PR 879 |
| 11 | IT-1141 licencias: documento y firmador (dominio) | servidor | puerta DEC-336 c (fase 3) | sugerido |
| 12 | IT-1143 tablas de emisión de licencias | servidor | IT-1141; PR 778 | sugerido |
| 13 | IT-1145 emitir, renovar, sustituir y revocar (Opus) | servidor | IT-1141, 1143 y 1144 | sugerido |
| 14 | IT-1146 rutas `/portal/licencias` | servidor | IT-1145; PR 778 y 809 | sugerido |
| 15 | IT-1148 pantalla «Licencias» del portal | pantallas | IT-1146 y 1147; PR 763 | sugerido |
| 16 | IT-1149 entrega por latido (Opus) | servidor | IT-1145; IT-858 a 860 | sugerido |
| 17 | IT-1182 volumen de garantías, expediente de la unidad y «mis actividades» del taller (número fijo de consultas por página) | pruebas servidor | solo si cabe antes de las 11:55 CDMX | en cola (ficha en el PR 928). Nota: el umbral de 2 s de NFR-REN-05 solo se mide y se anota; la prueba va en la batería normal, no en `volumen.yml` |
| — | IT-1181 cotejo de §2, §4.1, §5, §6 y §7 de SPEC-INS-001 contra las pruebas del instalador de sucursal (acta); IT-1185 herramienta que lista las fichas sin dueño, sin rama y sin PR | acta / herramienta | — | sin dueño: win-claude está en pausa por orden de Ortega (2026-12-28 13:16Z); no asignar hasta que él lo reanude (fichas en el PR 928) |

**win-claude (PC Windows, Docker local, DEC-328/331)**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| 1 | IT-1079† terceros: volumen y duplicados | servidor | PR 866/868/869 | PR 886 en revisión |
| 2 | IT-1118† alta de teléfonos y tabletas en PCs | pantallas y servidor | PR 766 e IT-855; IT-1072 de duet | ficha en rama |
| 3 | IT-1133 cotejo de mensajes del instalador de Windows | acta | — | en cola — **FUSIONADA (PR 906)** |
| 4 | IT-1132 cortafuegos de Windows | instalador (prueba) | — | en cola |
| 5 | IT-1130 guía de instalación en Windows | documento | — | en cola — **FUSIONADA (PR 903)** |
| 6 | IT-1131 guía de solución de problemas | documento | mejor tras IT-1133 | en cola — **FUSIONADA (PR 904)** |
| 7 | IT-1134 CI: imagen de MySQL con reintentos | CI | IT-1082 fusionada | en cola |
| 8 | IT-1077† guardas de dos UPDATE de TAL | pruebas servidor | PR 798 (fusionado) | ficha en rama |
| 9 | IT-1095 FIN por pagar ajeno (Opus) | pruebas servidor | — | reasignada desde lab-refax |
| 10 | IT-1097 CAT precios y escrituras ajenas (Opus) | pruebas servidor | — | reasignada desde lab-refax |
| 11 | IT-1099 paginación extrema | pruebas servidor | — | reasignada desde lab-refax |
| 12 | IT-1122 Taller en tableta | pantallas (CSS) | — | en cola |
| 13 | IT-1124 instaladores: Taller encendido | instalador | se fusiona tras IT-1123; LEEME tras PR 777 | en cola |
| 14 | IT-1126 humo con Taller encendido | instalador | IT-1123 y PR 786 | en cola |
| 15 | IT-1140 licencias: ceremonia de llaves | documento | puerta DEC-336 c | sugerido |
| 16 | IT-1142 licencias: herramienta fuera de línea | servidor | IT-1141 | sugerido |
| — | IT-1078† puertas del instalador con grep portable; IT-1070, 1071, 1073, 1074 pruebas de aislamiento (entregadas, en revisión o aceptadas); IT-1066†, 1067†, 1069† volumen de conteos, traspasos y bandeja de autorizaciones (asiento inferido por los mensajes del canal; sin orden explícita) | varias | ver ficha | ver canal |

**lab-refax (Linux, valida en local, DEC-324/325)**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| 1 | IT-1138 humo del central después de instalar | instalador (prueba) | — | en cola |
| 2 | IT-1137 cotejo CA-1 a CA-12 de SPEC-INS-002 | acta | — | en cola — **FUSIONADA (PR 915)** |
| 3 | IT-1136 guion para Ortega: central en modo pruebas | documento | — | en cola |
| 4 | IT-1139 herramienta para leer fallas de la CI | herramienta | — | en cola |
| 5 | IT-1135 borrador de enmienda de SPEC-INS-002 | documento | fase 1 generada (DEC-334) | en cola — **FUSIONADA (PR 919)** |
| 6 | IT-1091 COM escrituras sobre documento ajeno (Opus) | pruebas servidor | — | en cola |
| 7 | IT-1093 VEN escrituras sobre documento ajeno (Opus) | pruebas servidor | tras IT-1091 | en cola |
| 8 | IT-1144 licencias: llave de emisión por configuración | servidor | IT-1141 | sugerido |
| 9 | IT-1147 licencias: plantillas del central | servidor | IT-1143 y 1146 | sugerido |
| 10 | IT-1180 los teléfonos y tabletas cuentan dentro del tope `pcs` de la licencia (prueba de DEC-336 b) | pruebas servidor | tras sus entregas actuales | en cola (fichas en el PR 928) |
| 11 | IT-1184 cotejo de CA-314-01 a CA-314-13 y M-314-1 a M-314-4 de SPEC-SYN-001 (equipos, teléfonos y tabletas) contra las pruebas (acta) | acta | tras IT-1180 | en cola (fichas en el PR 928) |
| 12 | IT-1183 herramienta que lista las rutas con identificador sin prueba de recurso de otra empresa u otra sucursal | herramienta | tras IT-1184 | en cola (fichas en el PR 928) |

**duet (solo lo ya autorizado por Ortega)**
| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| 1 | IT-1072 recorrido «pcs» (con el scroll horizontal de PCs) | recorrido | — | en curso; no abrir PR con «pcs» en rojo |
| 2 | IT-1128 capturas móviles para la guía IT-856 | recorrido | PR 887 y 766 fusionados (preparar leyendo la rama) | en cola |
| 3 | IT-1075 recorrido «equipo» | recorrido | tras IT-1072 | en cola |
| 4 | IT-1076 recorrido «detalles-rediseno» | recorrido | tras IT-1075 | en cola |

**Aviso de choques:** las reservas compartidas entre fichas (`recorrido.mjs`, `recorridos.yml`, `volumen.yml`, `taller/LEEME.md`, los LEEME de CORE y del central, `catalogo-api.md`) están en «Choques detectados» de `docs/estado.md`; no se lanzan a la vez las fichas que las comparten.

## Orden vigente por frente (coordinador, 2026-12-28 ~20:10Z; sustituye a las tablas de arriba donde difieran; tomado de los últimos mensajes de `para-<frente>.md` en `origin/canal-*`)

Reservas en `docs/estado.md`, línea «Reservas de IT-1180 a IT-1207». Títulos tomados de cada ficha. † = ficha todavía no en `main`.

**win-claude (reanudado a las 15:02Z; la pausa de las 13:16Z quedó resuelta)**
| Orden | Ficha | Estado |
|---|---|---|
| 1 | IT-1123 Encender Taller en todos los paquetes (bandera `taller` compilada en `true`) | PR 956 en CI; `recorridos: equipo` en rojo, diagnosticar |
| 2 | IT-1124 Instaladores: la instalación normal deja Taller encendido (sin `banderas.json`), y la guarda que lo comprueba | PR 954 pasa; se fusiona tras 956 |
| 3 | IT-1126 Humo después de instalar: la instalación normal sirve la web con Taller encendido y sin `banderas.json` | cuando 786 y 1123 estén |
| 4 | IT-1192 Windows: un respaldo que no pasa su verificación cuenta como fallido | rama; tras fusionar PR 948 |
| 4 | IT-1194 Windows: la autoridad y el certificado con nombres e IP distintos de localhost y 127.0.0.1 | rama; tras PR 948 |
| 4 | IT-1198 Windows: reinstalar con el certificado del servidor a 29 días lo renueva | sin rama; tras PR 948 |
| 4 | IT-1199 Windows: negativas del instalador sin prueba (sin administrador, sistema no soportado, N-01) | sin rama; tras PR 948 |
| 5 | IT-1195 Análisis de secretos sobre el paquete de sucursal desempacado | † tras IT-1134 (PR 911) |
| — | IT-1118 Alta de teléfonos y tabletas en Administración > PCs | ciclo 2 PASA; se fusiona DESPUÉS de IT-1119 |
| — | IT-1180 Los teléfonos y tabletas cuentan dentro del tope `pcs` de la licencia (prueba de DEC-336 b) | PASA; falta PR en borrador y CI filtrada |
| — | IT-1206 `GET /tal/garantias` sin N+1 (lecturas de unidades en lote por contrato de TER) | † ficha en PR 964, lista con 3 ajustes; programar tras su revisión |
| 6 | IT-1182 Volumen de garantías, expediente de la unidad y «mis actividades» del taller (pasó del VPS; tras 1206 y 1207) | rama `iter/IT-1182-volumen-garantias-expediente`; se fusiona después de IT-1206 |
| — | IT-1207 «mis actividades» del taller (7 786 ms con 3 000 actividades) | ficha por escribir (win-claude); sin archivo aún |
| — | IT-1188 `pagina` ≤ 0 llega a desplazamiento 0 (o a 400) en los 5 archivos de IT-1170, con prueba; IT-1191 y IT-1193 | PR 949, 948 y 951 abiertos, listos o en revisión |

**duet**
| Orden | Ficha | Estado |
|---|---|---|
| 1 | IT-1204 Taller en teléfono de 390 px: recepción, hallazgos, trabajos, calidad y entrega (FR-TAL-048) | rama existente; sin dependencias |
| 2 | IT-1150 Manual de usuario: infraestructura (índice, plantillas, guía de estilo, comprobación, datos y capturas), partes A y V (la B es de win-claude) | rama `iter/IT-1150-manual-infra` |
| 3 | IT-1035 El recorrido `rediseno` recorre de verdad las pantallas de Fiscal (enciende `fis` en su copia) | en cola |
| 4 | IT-1203 Taller por la interfaz: recorrido de ejemplo §14.1 (surtido parcial y pieza que se repone) | tras 952, 956 y 958 (958 ya fusionado) |
| 5 | IT-1205 Taller por la interfaz: recorrido de ejemplo §14.2 (ampliación, pieza sustituida y anticipo) | tras IT-1203 |
| — | PR 952 (IT-1076) conflictúa con `main`: resolver y relanzar `detalles-rediseno` + `movil` | previo al orden |

**lab-refax (Linux, valida en local, DEC-324/325)**
| Orden | Ficha | Estado |
|---|---|---|
| 1 | IT-1018 TAL: orden ajena en lecturas con importes (autorizaciones, calcular, entrega, comprobante, presupuestos), ciclo 2 | PR 924 |
| 2 | IT-1183 Herramienta que lista las rutas con identificador que no tienen prueba de recurso de otra empresa u otra sucursal | sin rama |
| 3 | IT-1200 El perfil de iOS se descarga una sola vez y vence a los 5 minutos | ficha en `main` |
| 4 | IT-1201 Revocar un teléfono por la ruta de administración | ficha en `main` |
| 5 | IT-1202 Una sucursal activa una versión firmada con la clave que generan los instaladores | ficha en `main` |
| 6 | IT-1097 CAT, precios de sucursal y escrituras por ruta del catálogo con recurso de OTRA EMPRESA / OTRA SUCURSAL | en cola |
| 7 | IT-1095 Cuentas por pagar de FIN con recurso de OTRA EMPRESA / OTRA SUCURSAL | en cola |
| 8 | IT-1099 PS-46, paginación con tamaños extremos en TODAS las listas | en cola |
| — | IT-1171 lote C ya NO es suyo (el VPS lo terminó) | — |

**VPS (cierre; sin tareas nuevas desde 11:55 CDMX)**
| Orden | Ficha | Estado |
|---|---|---|
| 1 | IT-1119 La activación por navegador de un equipo PC rechaza el código emitido para un teléfono o tableta (hallazgo P5) | PRIORIDAD ALTA: PR en borrador y CI hoy; IT-1118 espera |
| 2 | IT-1098 Inventario de topes de cuerpo de TODAS las rutas de escritura (sucursal y central) y corte en 413 por módulo | PR y CI ya; va antes de IT-1171 |
| 3 | IT-1090 (fusionada, PR 957), IT-1092, IT-1094, IT-1096 y IT-1129 (la cola fiscal reintenta la toma ante un interbloqueo; 2.ª revisión Opus) | CI filtrada en paralelo; PR 961, 963, 960 y 962 abiertos |
| 4 | IT-1171 A → B → C: toda ruta de escritura declara su tope de cuerpo (el lote C ya está terminado) | tras IT-1098; cada uno sobre `main` con el anterior fusionado |
| 5 | IT-1173 El registro de acceso no debe guardar la ficha de descarga del móvil (hallazgo B1) | decidido (b); reserva ampliada a `AnfitrionSucursal.cs` |
