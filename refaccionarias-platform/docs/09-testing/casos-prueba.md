# Catálogo de casos de prueba

Fase 5 — 2026-11-29 — Estado: PROPUESTO. Generado a partir de `02-requirements/criterios-aceptacion.md` y de las historias de `07-backlog`; se regenera cuando cambian.

Todos los casos están **por automatizar**: no existe código. Durante la construcción, la columna Estado se actualiza desde las etiquetas de las pruebas.

- Sección 1: un caso por cada criterio de aceptación `AC-X-nn`, con el mismo número (`CP-X-nn`). Los pasos son los del escenario Gherkin.
- Sección 2: casos adicionales definidos en las historias (`CP-X-50` en adelante).
- Sección 3: cobertura de las reglas de negocio.
- Los escenarios entre módulos (`PI-…`) están en `pruebas-integracion.md` y los de seguridad (`PS-…`) en `pruebas-seguridad.md`.

## 1. Casos que automatizan criterios de aceptación

| Caso | Título | Verifica | Historias | Nivel |
|---|---|---|---|---|
| CP-CORE-01 | Un usuario no ve datos de otra sucursal | AC-CORE-01; FR-CORE-018, BR-CORE-001, BR-CORE-002 | US-CORE-004 | Integración y aceptación |
| CP-CORE-02 | La sucursal se toma de la sesión | AC-CORE-02; FR-CORE-018, BR-CORE-002 | US-CORE-004 | Integración y aceptación |
| CP-CORE-03 | Autorización de una excepción por otro usuario | AC-CORE-03; FR-CORE-009, BR-CORE-004, BR-CORE-011 | US-CORE-005, US-VEN-004 | Integración y aceptación |
| CP-CORE-04 | Nadie autoriza su propia excepción | AC-CORE-04; BR-CORE-011 | US-CORE-005 | Integración y aceptación |
| CP-CORE-05 | La acción sensible queda en bitácora | AC-CORE-05; FR-CORE-010, BR-CORE-003, BR-CORE-012 | US-CORE-006 | Integración y aceptación |
| CP-CORE-06 | Folios consecutivos con ventas simultáneas | AC-CORE-06; FR-CORE-013, BR-CORE-006 | US-CORE-008 | Integración y aceptación |
| CP-CORE-07 | No se habilita un módulo sin sus dependencias | AC-CORE-07; FR-CORE-014, BR-CORE-008 | US-CORE-009 | Integración y aceptación |
| CP-CORE-08 | Deshabilitar un módulo no borra datos | AC-CORE-08; FR-CORE-015, BR-CORE-008 | US-CORE-009 | Integración y aceptación |
| CP-SYN-01 | Terminal no autorizada | AC-SYN-01; FR-SYN-003, BR-SYN-001 | US-SYN-002 | Integración y aceptación |
| CP-SYN-02 | El código de enrolamiento vence y es de un solo uso | AC-SYN-02; FR-SYN-002, BR-SYN-002 | US-SYN-001 | Integración y aceptación |
| CP-SYN-03 | Enrolar sin internet | AC-SYN-03; FR-SYN-002 | US-SYN-001 | Integración y aceptación |
| CP-TER-01 | Un proveedor que también es cliente no se duplica | AC-TER-01; FR-TER-001, FR-TER-008, BR-TER-001 | US-TER-001 | Integración y aceptación |
| CP-TER-02 | La unidad conserva su historial al cambiar de propietario | AC-TER-02; FR-TER-012, BR-TER-004 | US-TER-006, US-TAL-002 | Integración y aceptación |
| CP-CAT-01 | El cambio de precio no altera lo ya emitido | AC-CAT-01; FR-CAT-009, BR-CAT-002 | US-CAT-004, US-VEN-007 | Integración y aceptación |
| CP-CAT-02 | La importación con errores no aplica nada | AC-CAT-02; FR-CAT-013, BR-CAT-001 | US-CAT-002 | Integración y aceptación |
| CP-AUT-01 | Búsqueda por número normalizado | AC-AUT-01; FR-AUT-007, BR-AUT-003 | US-AUT-003 | Integración y aceptación |
| CP-AUT-02 | La compatibilidad no se infiere del nombre | AC-AUT-02; FR-AUT-006, BR-AUT-001 | US-AUT-002, US-AUT-004 | Integración y aceptación |
| CP-AUT-03 | Motor obligatorio | AC-AUT-03; FR-AUT-009, BR-AUT-002 | US-AUT-004 | Integración y aceptación |
| CP-AUT-04 | Una versión parcial del catálogo no se activa | AC-AUT-04; FR-AUT-003, BR-AUT-005 | US-AUT-001 | Integración y aceptación |
| CP-INV-01 | Un movimiento no se edita | AC-INV-01; FR-INV-002, BR-INV-001 | US-INV-002, US-INV-008 | Integración y aceptación |
| CP-INV-02 | El saldo coincide con los movimientos | AC-INV-02; FR-INV-004, BR-INV-002 | US-INV-002, US-INV-005 | Integración y aceptación |
| CP-INV-03 | La reserva reduce el disponible, no la existencia | AC-INV-03; FR-INV-006, BR-INV-004 | US-INV-004 | Integración y aceptación |
| CP-INV-04 | Dos terminales venden la última pieza | AC-INV-04; FR-VEN-005 | US-VEN-003 | Integración y aceptación |
| CP-INV-05 | La misma solicitud no descuenta dos veces | AC-INV-05; FR-INV-017, BR-INV-009 | US-CORE-011, US-INV-002, US-VEN-003 | Integración y aceptación |
| CP-INV-06 | Venta en negativo apagada por defecto | AC-INV-06; FR-INV-014, BR-INV-006 | US-INV-011 | Integración y aceptación |
| CP-INV-07 | Diferencia de conteo con autorización | AC-INV-07; FR-INV-009, BR-INV-005 | US-INV-007 | Integración y aceptación |
| CP-INV-08 | Mercancía en tránsito | AC-INV-08; FR-INV-013, BR-INV-007 | US-INV-009 | Integración y aceptación |
| CP-INV-09 | Costo promedio ponderado | AC-INV-09; FR-INV-012, BR-INV-008 | US-INV-006, US-COM-002 | Integración y aceptación |
| CP-COM-01 | Recepción parcial | AC-COM-01; FR-COM-003, BR-COM-002 | US-COM-002 | Integración y aceptación |
| CP-VEN-01 | Solo se aplica el mayor descuento | AC-VEN-01; FR-VEN-007, BR-VEN-004 | US-VEN-001 | Integración y aceptación |
| CP-VEN-02 | Descuento de cliente fuera de vigencia | AC-VEN-02; FR-VEN-007, BR-VEN-005 | US-TER-003, US-VEN-001 | Integración y aceptación |
| CP-VEN-03 | Precio bajo el margen mínimo | AC-VEN-03; FR-VEN-008, BR-VEN-006 | US-CAT-005, US-VEN-004 | Integración y aceptación |
| CP-VEN-04 | La venta se confirma completa o no se confirma | AC-VEN-04; FR-VEN-005, BR-VEN-008 | US-VEN-003 | Integración y aceptación |
| CP-VEN-05 | La venta guarda copia de los datos | AC-VEN-05; FR-VEN-004, BR-VEN-007 | US-VEN-002, US-POS-003 | Integración y aceptación |
| CP-VEN-06 | Cotización convertida sin recaptura | AC-VEN-06; FR-VEN-002, BR-VEN-002 | US-VEN-008 | Integración y aceptación |
| CP-VEN-07 | Faltante sin decidir | AC-VEN-07; FR-VEN-006, BR-VEN-003 | US-VEN-002 | Integración y aceptación |
| CP-VEN-08 | Cancelación con reversa | AC-VEN-08; FR-VEN-009, BR-VEN-009 | US-VEN-009 | Integración y aceptación |
| CP-VEN-09 | No se devuelve más de lo vendido | AC-VEN-09; FR-VEN-010, BR-VEN-013 | US-VEN-010 | Integración y aceptación |
| CP-VEN-10 | Línea surtida por su origen | AC-VEN-10; FR-VEN-014, BR-VEN-011 | US-VEN-012 | Integración y aceptación |
| CP-POS-01 | Sin turno no se cobra | AC-POS-01; FR-POS-001, BR-POS-001 | US-POS-001 | Integración y aceptación |
| CP-POS-02 | Corte con diferencia | AC-POS-02; FR-POS-007, BR-POS-003 | US-POS-005 | Integración y aceptación |
| CP-POS-03 | Pago con tarjeta sin referencia | AC-POS-03; FR-POS-004, BR-POS-002 | US-POS-002 | Integración y aceptación |
| CP-FIN-01 | Crédito excedido | AC-FIN-01; FR-FIN-002, BR-FIN-002 | US-VEN-006, US-FIN-001 | Integración y aceptación |
| CP-FIN-02 | Crédito compartido en la empresa | AC-FIN-02; FR-FIN-001, BR-FIN-001 | US-FIN-001 | Integración y aceptación |
| CP-FIN-03 | Abono aplicado a documentos | AC-FIN-03; FR-FIN-004, BR-FIN-003 | US-FIN-002 | Integración y aceptación |
| CP-FIS-01 | Un documento se factura una sola vez | AC-FIS-01; FR-FIS-004, BR-FIS-002 | US-FIS-002, US-FIS-006 | Integración y aceptación |
| CP-FIS-02 | Sin datos fiscales la venta no se detiene | AC-FIS-02; FR-FIS-005, BR-FIS-001 | US-FIS-004 | Integración y aceptación |
| CP-FIS-03 | Timbrado sin conexión | AC-FIS-03; FR-FIS-008, BR-FIS-004 | US-FIS-003 | Integración y aceptación |
| CP-CRM-01 | Una tarea necesita responsable y fecha | AC-CRM-01; FR-CRM-002, BR-CRM-002 | US-CRM-002 | Integración y aceptación |
| CP-CRM-02 | Cotizaciones por vencer | AC-CRM-02; FR-CRM-005 | US-CRM-003 | Integración y aceptación |
| CP-CRM-03 | El CRM funciona sin inventarios | AC-CRM-03; FR-CRM-001 | US-CRM-001 | Integración y aceptación |
| CP-TAL-01 | Recepción con datos mínimos | AC-TAL-01; FR-TAL-004, BR-TAL-020 | US-TAL-004 | Integración y aceptación |
| CP-TAL-02 | Campo obligatorio configurado | AC-TAL-02; FR-TAL-005, BR-TAL-020 | US-TAL-003 | Integración y aceptación |
| CP-TAL-03 | Transición no permitida | AC-TAL-03; FR-TAL-011, BR-TAL-002 | US-TAL-004 | Integración y aceptación |
| CP-TAL-04 | Evidencia de la autorización | AC-TAL-04; FR-TAL-020, BR-TAL-004 | US-TAL-008, US-TAL-009 | Integración y aceptación |
| CP-TAL-05 | Reserva al autorizar | AC-TAL-05; FR-TAL-031, BR-TAL-006 | US-TAL-008 | Integración y aceptación |
| CP-TAL-06 | No se surte lo no autorizado | AC-TAL-06; FR-TAL-032, BR-TAL-003 | US-TAL-012 | Integración y aceptación |
| CP-TAL-07 | La salida ocurre al entregar al técnico | AC-TAL-07; FR-TAL-032, BR-TAL-007 | US-TAL-013 | Integración y aceptación |
| CP-TAL-08 | No se entrega más de lo autorizado | AC-TAL-08; FR-TAL-032, BR-TAL-008 | US-TAL-013 | Integración y aceptación |
| CP-TAL-09 | Devolución de sobrante | AC-TAL-09; FR-TAL-033, BR-TAL-009 | US-TAL-015 | Integración y aceptación |
| CP-TAL-10 | El cobro de la orden no descuenta inventario | AC-TAL-10; FR-TAL-041, FR-POS-011, BR-TAL-010 | US-POS-007, US-TAL-021 | Integración y aceptación |
| CP-TAL-11 | No se cierra con pendientes | AC-TAL-11; FR-TAL-040, BR-TAL-011 | US-TAL-020 | Integración y aceptación |
| CP-TAL-12 | El documento comercial no se duplica | AC-TAL-12; FR-TAL-041, BR-TAL-012 | US-TAL-020 | Integración y aceptación |
| CP-TAL-13 | Se cobra lo consumido neto y la mano de obra realizada | AC-TAL-13; FR-TAL-041, BR-TAL-019 | US-TAL-014, US-TAL-020 | Integración y aceptación |
| CP-TAL-14 | Entrega sin pago | AC-TAL-14; FR-TAL-042, BR-TAL-013 | US-TAL-021 | Integración y aceptación |
| CP-TAL-15 | Mano de obra bajo el precio mínimo | AC-TAL-15; FR-TAL-029, BR-TAL-014 | US-TAL-006 | Integración y aceptación |
| CP-TAL-16 | El mismo servicio dos veces | AC-TAL-16; FR-TAL-029, BR-TAL-014 | US-TAL-006 | Integración y aceptación |
| CP-TAL-17 | Trabajo adicional | AC-TAL-17; FR-TAL-022, BR-TAL-005 | US-TAL-017 | Integración y aceptación |
| CP-TAL-18 | Control de calidad independiente | AC-TAL-18; FR-TAL-039, BR-TAL-018 | US-TAL-019 | Integración y aceptación |
| CP-TAL-19 | Cancelación con reservas | AC-TAL-19; FR-TAL-014, BR-TAL-017 | US-TAL-026 | Integración y aceptación |
| CP-TAL-20 | La garantía nace en la entrega | AC-TAL-20; FR-TAL-043, BR-TAL-015 | US-TAL-023 | Integración y aceptación |
| CP-TAL-21 | Tablero del taller | AC-TAL-21; FR-TAL-045 | US-TAL-025 | Integración y aceptación |
| CP-TAL-22 | El expediente incluye lo recomendado y no autorizado | AC-TAL-22; FR-TAL-010, FR-TAL-016 | US-TAL-002 | Integración y aceptación |

## 2. Casos adicionales definidos en las historias

| Caso | Qué verifica | Historia | Requisitos | Nivel |
|---|---|---|---|---|
| CP-CORE-50 | Dado un sistema recién instalado, cuando completo el asistente inicial, entonces existen organización, empresa, sucursal y un usuario administrador, y una sucursal suspendida rechaza operaciones nuevas | US-CORE-001 | FR-CORE-001, FR-CORE-002, FR-CORE-003 | Integración |
| CP-CORE-51 | Dado un usuario bloqueado, cuando intenta iniciar sesión, entonces se rechaza y queda en bitácora | US-CORE-002 | FR-CORE-004 | Integración |
| CP-CORE-52 | Dados 5 intentos fallidos, cuando intento de nuevo, entonces la cuenta está bloqueada temporalmente | US-CORE-003 | FR-CORE-005, FR-CORE-006 | Integración |
| CP-CORE-53 | Dada la pantalla bloqueada con el candado, o la sesión vencida, cuando vuelvo, entonces se pide mi contraseña y conservo lo capturado (sin bloqueo por inactividad, DEC-092) | US-CORE-003 | FR-CORE-005, FR-CORE-006 | Integración |
| CP-CORE-54 | Dado un parámetro con valor en empresa y otro en sucursal, cuando se consulta desde esa sucursal, entonces rige el de la sucursal | US-CORE-007 | FR-CORE-011, FR-CORE-012 | Integración |
| CP-CORE-55 | Dado un archivo de tipo no permitido, cuando lo adjunto, entonces se rechaza. Dado un archivo adjunto, entonces no puede sobrescribirse | US-CORE-010 | FR-CORE-016, FR-TER-010 | Integración |
| CP-CORE-56 | Dada una tarea programada que falla, entonces queda registrada y se avisa al administrador | US-CORE-011 | FR-CORE-021, FR-CORE-022 | Integración |
| CP-CORE-57 | Dado un respaldo de ayer, cuando se restaura en un equipo limpio, entonces los saldos coinciden con sus movimientos y no hay folios duplicados | US-CORE-012 | FR-CORE-023 | Integración |
| CP-CORE-58 | Dado un aviso dirigido a un rol, entonces lo ven solo los usuarios con ese rol en esa sucursal | US-CORE-013 | FR-CORE-017 | Integración |
| CP-CORE-60 | Dado un usuario sin alcance de organización, cuando cambia o quita un valor de parámetro de nivel organización, entonces se rechaza y el valor no cambia (DEC-204; pendiente de construir) | US-CORE-007 | FR-CORE-011 | Integración |
| CP-CORE-61 | Dados un acceso aceptado, un cierre y un rechazo, cuando consulto el historial, entonces veo los registros con su estado y motivo, en orden descendente (DEC-226) | US-CORE-003 | FR-CORE-006 | Integración |
| CP-CORE-62 | Dado quien consulta sin sesión, sin el permiso o con el permiso solo en una sucursal, entonces recibe 401, 403 y 403 (DEC-226) | US-CORE-003 | FR-CORE-006 | Integración |
| CP-CORE-63 | Dado un usuario de otra empresa u organización o un identificador inexistente, entonces ambos responden 404 `core.no_existe` con el mismo cuerpo salvo los datos de rastreo (DEC-226) | US-CORE-003 | FR-CORE-006 | Integración |
| CP-CORE-64 | Dado un usuario con accesos en sucursales de dos empresas, entonces cada administrador ve y cuenta solo los de la suya (DEC-226) | US-CORE-003 | FR-CORE-006 | Integración |
| CP-CORE-65 | Dados más registros que una página y un `tamano` fuera de rango, entonces `total` es correcto, sin repetidos ni huecos, y el tamaño se acota según la convención de listas (DEC-226) | US-CORE-003 | FR-CORE-006 | Integración |
| CP-CORE-66 | En pantalla: dado el detalle de un usuario, cuando abro y pagino el historial solo con teclado, entonces se completa sin ratón; hay estado vacío y mensaje de error (DEC-226; pantalla pendiente de construir) | US-CORE-003 | FR-CORE-006 | Interfaz |
| CP-SYN-50 | Dada una terminal de tipo almacén (DEC-095), cuando abre la caja, entonces se rechaza | US-SYN-002 | FR-SYN-003, FR-SYN-004 | Integración |
| CP-SYN-51 | Dado el corte de internet, cuando pasan 10 segundos, entonces la terminal lo indica y la venta sigue disponible | US-SYN-003 | FR-SYN-005 | Integración |
| CP-SYN-52 | Dada una venta que falla al confirmarse, entonces no existe su evento; dada una venta confirmada, entonces existe exactamente uno | US-SYN-004 | FR-SYN-006 | Integración |
| CP-TER-50 | Dado un tercero con dos contactos, cuando marco uno como principal, entonces solo uno queda como principal | US-TER-002 | FR-TER-003, FR-TER-004 | Integración |
| CP-TER-51 | Dado un tercero con ventas, cuando intento eliminarlo, entonces solo puedo inactivarlo | US-TER-003 | FR-TER-006, FR-TER-007, FR-TER-011 | Integración |
| CP-TER-52 | Dado un cliente con cotizaciones, ventas y devoluciones, cuando abro su ficha, entonces las veo en orden cronológico; con un módulo deshabilitado su sección queda solo de lectura (prevalece, DEC-204; construido en IT-200 e IT-203) | US-TER-004 | FR-TER-009, FR-CRM-004 | Integración |
| CP-TER-53 | Dada una unidad con un identificador ya registrado, cuando la capturo de nuevo, entonces se me muestra la existente | US-TER-005 | FR-TER-012, FR-AUT-011 | Integración |
| CP-TER-54 | Dado un usuario con `ter.tercero.editar_contacto` sin `editar`, cuando agrega o corrige contactos y direcciones, entonces se guarda con bitácora y evento; y cuando intenta cambiar datos, roles, condiciones, estado o bloqueo, entonces recibe 403 (SPEC-TER-001 §5.2, provisional) | US-TER-002 | FR-TER-003, FR-TER-004 | Integración (`PermisoLimitadoDeTercerosPruebas`) |
| CP-TER-55 | Dado un usuario sin ninguno de los dos permisos, cuando escribe un contacto o dirección, entonces 403 sin rastro; y la ficha no ofrece Nuevo contacto (SPEC-TER-001 §5.2) | US-TER-002 | FR-TER-003, FR-TER-004 | Integración y pantalla (`tercero-ficha.spec.ts`) |
| CP-CAT-50 | Dado un código interno existente, cuando lo repito, entonces se rechaza | US-CAT-001 | FR-CAT-001, FR-CAT-002, FR-CAT-003, FR-CAT-004, FR-CAT-005, FR-CAT-015 | Integración |
| CP-CAT-51 | Dado un servicio, entonces no admite existencias | US-CAT-001 | FR-CAT-001, FR-CAT-002, FR-CAT-003, FR-CAT-004, FR-CAT-005, FR-CAT-015 | Integración |
| CP-CAT-52 | Dado un catálogo de 50 000 productos, cuando busco, entonces obtengo resultados en 1 segundo o menos | US-CAT-003 | FR-CAT-016 | Rendimiento |
| CP-CAT-53 | Dado un concepto comercial, entonces puede venderse y no genera movimiento de inventario | US-CAT-006 | FR-CAT-017 | Integración |
| CP-AUT-50 | Dada una aplicación sin revisar, entonces se muestra con la marca "verificar" | US-AUT-002 | FR-AUT-004, FR-AUT-005, FR-AUT-006 | Integración |
| CP-AUT-51 | Dado un número con referencia cruzada, cuando lo busco, entonces aparecen sus equivalentes | US-AUT-003 | FR-AUT-007, FR-AUT-008 | Integración |
| CP-AUT-52 | Dada una parte sin existencia, cuando abro su ficha, entonces veo alternativas con existencia y la opción de cotizar | US-AUT-005 | FR-AUT-010 | Integración |
| CP-AUT-53 | Dada una unidad sin placa ni serie, entonces se registra con identificador interno | US-AUT-006 | FR-AUT-012 | Integración |
| CP-INV-50 | Dado un almacén con existencia, cuando intento inactivarlo, entonces se impide | US-INV-001 | FR-INV-001 | Integración |
| CP-INV-51 | Dada una carga de apertura, entonces cada producto tiene un movimiento de entrada de apertura con costo y el saldo coincide | US-INV-003 | FR-INV-002, FR-CAT-013 | Integración |
| CP-INV-52 | Dada una reserva vencida, cuando corre la tarea, entonces queda liberada y registrada | US-INV-004 | FR-INV-006, FR-INV-007 | Integración |
| CP-INV-53 | Dado un producto cuyo disponible cruza el mínimo, entonces aparece en la sugerencia con la cantidad para llegar al máximo | US-INV-010 | FR-INV-008, FR-INV-015, FR-COM-009 | Integración |
| CP-INV-54 | Dado el parámetro encendido y una salida autorizada, cuando se registra la entrada, entonces el negativo desaparece de la lista | US-INV-011 | FR-INV-014 | Integración |
| CP-INV-55 | Existencia 10, reservado 8; corregir 5. Resultado: 422 `com.recepcion.correccion_afecta_reservas`, `faltante` 3 y las reservas; nada escrito (ni recepción correctiva, ni movimiento, ni bitácora, ni evento) | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-56 | Igual, corregir 2. Resultado: Pasa; disponible 0 | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-57 | Liberar una reserva de 3 y corregir 5. Resultado: Pasa; `inv.reserva.liberada` y luego `com.recepcion.corregida` | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-58 | Parte ya vendida: existencia 3, reservado 0; corregir 5. Resultado: Sigue `com.recepcion.correccion_sin_existencia` (sin cambio) | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-59 | Corrección y una reserva nueva del mismo producto a la vez. Resultado: Se serializan por el saldo; nunca disponible negativo sin que una de las dos falle | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-60 | Corrección de piezas dañadas en almacén no vendible con reserva. Resultado: Misma regla | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-61 | Devolución y cancelación de una venta (compensación de salidas). Resultado: Sin cambio (regresión) | US-COM-002 | FR-COM-002, 003 | Integración |
| CP-INV-62 | A cerrado sin autorizar; abrir B con el mismo producto. Resultado: 422 `producto_en_otro_conteo` con `conteoId` de A y `estado: "cerrado"` | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-63 | A cerrado; capturar en B (abierto con otros productos) un producto no esperado que está en A. Resultado: Mismo 422 | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-64 | A autorizado o cancelado; abrir B. Resultado: Pasa; la foto de B ya trae el ajuste de A | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-65 | Datos previos: A y B cerrados del mismo producto (insertados por la prueba); autorizar A y luego B. Resultado: A pasa; B 422 `ajuste_posterior` en esa línea; B con `lineaIds` sin ella pasa y solo ajusta las demás | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-66 | Autorizar A y B a la vez (datos previos). Resultado: Uno pasa; el otro recibe `ajuste_posterior`; la existencia cambia una sola vez | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-67 | Conteo con ventas entre el cierre y la autorización. Resultado: Diferencia igual a la del cierre (regresión) | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-68 | Dos almacenes distintos con el mismo producto. Resultado: Independientes | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-69 | Foto 10; capturar 10; salida de 2; cerrar. Resultado: `movimientosDurante` 0, diferencia 0, existencia 8 | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-70 | Foto 10; capturar 10; entrada de 5; cerrar. Resultado: Diferencia 0 (sin faltante falso), existencia 15 | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-71 | Foto 10; salida de 2; capturar 7; cerrar; autorizar. Resultado: `movimientosDurante` −2, diferencia −1, existencia 7 | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-72 | Capturar 10; salida de 2; recapturar 8; cerrar. Resultado: `movimientosDurante` −2, diferencia 0; la captura anterior queda en bitácora | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-73 | Dos líneas capturadas antes y después de una salida de cada producto; capturar la segunda no reenvía la primera. Resultado: Cada línea usa su propio corte | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-74 | Producto fuera del alcance, con 6 al abrir; salida de 1; capturar 5; salida de 2; cerrar. Y otro sin existencia, capturado con 3. Resultado: El primero: foto 6, movimientos −1, diferencia 0. El segundo: foto 0, diferencia +3 | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-75 | Salida y captura del mismo producto a la vez, repetido. Resultado: La salida queda toda antes o toda después del corte; en ambos órdenes la diferencia es coherente con `movimientosDurante`; sin error 500 | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-76 | Línea con captura y sin corte (insertada por la prueba); cerrar; recapturar; cerrar. Resultado: Primero 422 `recaptura_requerida` y el conteo sigue `abierto`; después cierra | US-INV-007 | FR-INV-009 | Integración |
| CP-INV-77 | Saldo alterado; verificar; consultar la última. Resultado: Una diferencia con `detectado`, `vigente` y `persiste` verdadero; el saldo no cambió | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-78 | Sucursal sin verificación; sin diferencias. Resultado: `verificacion` nula; después `diferencias` 0 y `datos` vacío | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-79 | Alterar existencia, reservado y en tránsito (con reserva parcialmente consumida y traspaso parcialmente recibido); recalcular. Resultado: Los tres iguales al origen; la verificación siguiente da 0 | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-80 | Recalcular y comparar antes y después movimientos, reservas, traspasos, costo promedio y negativos pendientes. Resultado: Ninguna fila cambió ni se agregó | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-81 | Fila de saldo faltante con movimientos; sucursal sin ninguna fila de saldo; almacén desactivado. Resultado: Salen como diferencia; el recálculo crea o corrige el saldo | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-82 | 120 diferencias. Resultado: `diferencias` 120, `detalle` y `datos` con 100; al recalcularlos y verificar, quedan 20 | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-83 | Recalcular un par que coincide; repetir con la misma clave; misma clave con otro cuerpo. Resultado: `recalculado` falso sin bitácora ni evento; la misma respuesta con una sola bitácora y un solo evento; 422 `core.idempotencia.cuerpo_distinto` | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-84 | Sin sesión; con solo `inv.existencia.consultar`; con el permiso en otra sucursal; par de otra empresa; campo `existencia` en el cuerpo. Resultado: 401; consulta 200 y los `POST` 403; 403; 404 sin escribir; el campo no tiene efecto | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-85 | Producto en conteo `abierto` y en `cerrado`, con existencia distinta; cancelar el conteo y repetir. Y otro con solo reservado distinto. Resultado: 422 `producto_en_conteo` sin escribir nada; después recalcula. El segundo recalcula con el conteo vivo | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-86 | Dos líneas, la segunda inválida; motivo vacío; 101 líneas; línea repetida; reservado calculado negativo. Resultado: Error correspondiente y la primera tampoco cambia | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-87 | Recálculo a la vez que salidas, entradas, reservas y recepciones del mismo producto, repetido. Resultado: Al final saldo = suma de su origen; sin abrazo mortal ni error 500 | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-88 | Suma de movimientos menor que lo reservado, y menor que cero. Resultado: Se aplica; `disponibleNegativo` verdadero; no se crea negativo pendiente | US-INV-005 | FR-INV-005 | Integración |
| CP-INV-89 | Pantalla: nunca verificada, sin diferencias, con diferencias, sin permiso de recalcular, error de conteo; todo con teclado. Resultado: Se completa sin ratón; sin permiso no hay acciones; mensajes en español | US-INV-005 | FR-INV-005 | Interfaz |
| CP-COM-50 | Dada una recepción, entonces el historial de costo del proveedor tiene un registro nuevo | US-COM-001 | FR-COM-001, FR-COM-010 | Integración |
| CP-COM-51 | Dada una recepción de 10 con 4 ya devueltas, cuando devuelvo 7, entonces se rechaza | US-COM-003 | FR-COM-004 | Integración |
| CP-VEN-50 | Dada una venta en espera, entonces no tiene folio ni afecta existencias; al recuperarla conserva sus líneas | US-VEN-005 | FR-POS-003 | Integración |
| CP-VEN-51 | Dada una cotización cuya vigencia terminó, cuando corre la tarea, entonces queda vencida | US-VEN-007 | FR-VEN-001, FR-VEN-003 | Integración |
| CP-VEN-52 | Dada una devolución con saldo a favor, cuando el cliente compra de nuevo, entonces puede aplicarlo | US-VEN-010 | FR-VEN-010, FR-FIN-012 | Integración |
| CP-VEN-53 | Dado un anticipo de 500.00 aplicado a un documento de 1,200.00, entonces queda por cobrar 700.00 y el saldo del anticipo es 0.00. Aplicar más que el saldo se rechaza | US-VEN-011 | FR-VEN-013, FR-FIN-011 | Integración |
| CP-VEN-54 | Con la extensión automotriz activa, dada una búsqueda por vehículo, cuando cotizo una parte encontrada, entonces la cotización registra ese vehículo (BR-AUT-008; DEC-204; DEC-207; servidor en IT-201, SPEC-VEN-002 §14: `CotizacionContextoPruebas`; interfaz en IT-208: `contexto-de-busqueda.spec.ts` y `pase-a-cotizacion.spec.ts`) | US-VEN-007 | FR-VEN-001, FR-AUT-010 | Integración |
| CP-POS-50 | Dada una caja con turno abierto, cuando otro usuario intenta abrirla, entonces se impide | US-POS-001 | FR-POS-001 | Integración |
| CP-POS-51 | Dado un total de 1,814.24 y un pago en efectivo de 2,000.00, entonces el cambio es 185.76 | US-POS-002 | FR-POS-004, FR-POS-012 | Integración |
| CP-POS-52 | Dada una reimpresión, entonces lleva la marca de copia | US-POS-003 | FR-POS-005, FR-POS-010 | Integración |
| CP-POS-53 | Dado un retiro de 1,000.00, entonces el efectivo esperado del turno baja 1,000.00 | US-POS-004 | FR-POS-006 | Integración |
| CP-POS-54 | Dado un turno cerrado, cuando se reabre, entonces exige autorización y queda en bitácora | US-POS-005 | FR-POS-007, FR-POS-008 | Integración |
| CP-POS-55 | Dada una venta de contado de tres líneas, entonces se completa sin ratón | US-POS-006 | FR-POS-009 | Interfaz |
| CP-POS-56 | Dado un navegador sin espacio, cuando intento un cobro en cualquier forma de pago, un anticipo, una devolución de dinero, un retiro o un depósito, entonces se bloquea hasta que haya espacio (DEC-195, DEC-196) | US-POS-002 | FR-POS-004, 012 | Interfaz |
| CP-POS-57 | Dado un documento con un reembolso anterior, cuando imprimo el comprobante de una nueva operación de reembolso, entonces solo lo de esa operación sale como original y lo anterior sale marcado como copia (DEC-207) | US-POS-002 | FR-POS-004, 012 | Integración |
| CP-POS-58 | Dado que el negocio no ha entregado los datos del comprobante, cuando se imprime uno de venta, abono o anticipo, original o copia, entonces lleva la marca «DOCUMENTO DE PRUEBA» (provisional; H-06, DEC-224) | US-POS-003 | FR-POS-005 | Integración e interfaz |
| CP-POS-59 | Dado un turno abierto, cuando quien registra un retiro o una salida no tiene `pos.movimiento.autorizar_retiro` (ni basta `pos.corte.autorizar_diferencia`), entonces 403 `core.permiso.denegado`, no se guarda nada y queda el intento en bitácora; con el permiso se registra sin pedir a otra persona y bitácora y evento llevan quien autorizó; la entrada no lo pide (provisional; SPEC-POS-001 N7, DEC-234) | US-POS-003 | FR-POS-006 | Integración e interfaz |
| CP-FIS-50 | Dado un certificado cargado, entonces no puede leerse desde ninguna pantalla ni aparece en respaldos sin cifrar | US-FIS-001 | FR-FIS-013, FR-FIS-002 | Integración |
| CP-FIS-51 | Dado un rechazo del PAC por datos, entonces veo el motivo y la venta no cambia | US-FIS-002 | FR-FIS-001, FR-FIS-003, FR-FIS-004 | Integración |
| CP-FIS-52 | Dada una venta incluida en una global, cuando se pide su factura individual, entonces se impide | US-FIS-004 | FR-FIS-005 | Integración |
| CP-FIS-53 | Dada la devolución de una venta facturada, entonces existe un comprobante de egreso relacionado con la factura | US-FIS-005 | FR-FIS-006, FR-FIS-007 | Integración |
| CP-FIS-54 | aplicado a un documento con origen en una orden | US-FIS-006 | FR-FIS-011 | Integración |
| CP-FIS-55 | Egreso rechazado por el simulador (categoría `concepto`); se corrige la clave y se reintenta. Resultado: 201; egreso nuevo `pendiente` con `reintento_de_id`; timbra; revisión diaria sin diferencia | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-56 | Egreso descartado y reintentado. Resultado: Igual que 1 | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-57 | La tarea corre varias veces después del rechazo. Resultado: No crea ningún egreso por su cuenta (sin repetición automática) | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-58 | Dos reintentos simultáneos del mismo fallido, con distinto `comprobanteId`. Resultado: Uno 201; el otro 409 `ya_reintentada` o `ya_viva`; un solo egreso vivo | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-59 | Reintentar un reintento que también se rechazó. Resultado: Procede sobre el último; sobre el primero, 409 `ya_reintentada` | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-60 | Mismo `comprobanteId` y clave / otra clave. Resultado: 200 `yaExistia` en ambos; sin segundo egreso | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-61 | Factura base con cancelación en curso o sustituto vivo. Resultado: 422 `en_espera` con su motivo; nada escrito, sin folio consumido | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-62 | F13 sin uno de sus tres valores. Resultado: 422 `en_espera`, `configuracionIncompleta` | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-63 | Egreso `timbrado`, `pendiente`, `porConfirmar` o un ingreso. Resultado: 409 `transicion_no_valida` | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-64 | Sin `fis.factura.emitir`; comprobante de otra sucursal. Resultado: 403; 404 | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-65 | Carrera: reintento contra «Cancelar» de la factura base. Resultado: O el egreso nace y la cancelación ve `con_relacionados`, o el reintento responde `en_espera`; nunca un egreso relacionado con una factura cancelada | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-66 | Devolución de una venta en la global (F6). Resultado: El reintento arma el egreso al público en general relacionado con la global, como la tarea | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-67 | Evento y bitácoras. Resultado: `fis.comprobante.registrado` con `reintentoDeId` en la misma transacción; `fis_bitacora` y bitácora de CORE con el motivo | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-FIS-68 | `acciones` y `reintentable=true`. Resultado: Solo en los egresos de «`acciones` y consulta» | US-FIS-005 | FR-FIS-006, 007 | Integración |
| CP-CRM-50 | Dada una tarea que vence hoy, cuando abro la aplicación, entonces la veo en mis pendientes | US-CRM-002 | FR-CRM-002, FR-CRM-003 | Integración |
| CP-CRM-51 | Dado un presupuesto rechazado, entonces aparece en mi lista de seguimiento y puedo crear una tarea | US-CRM-004 | FR-CRM-006 | Integración |
| CP-REP-50 | Dado un conjunto de ventas conocido, entonces los totales del reporte coinciden con la suma de los documentos confirmados menos devoluciones | US-REP-001 | FR-REP-001, FR-REP-006, FR-REP-012 | Integración |
| CP-REP-51 | Dado el inventario de prueba, entonces la valuación es la suma de existencia por costo promedio | US-REP-002 | FR-REP-002 | Integración |
| CP-REP-52 | Dado un turno con diferencia, entonces aparece en el reporte con su autorizador | US-REP-003 | FR-REP-003, FR-REP-004 | Integración |
| CP-REP-53 | Dado un usuario sin permiso de costos, cuando abre el reporte, entonces no ve costo ni margen | US-REP-004 | FR-REP-005 | Integración |
| CP-REP-54 | Dado un conjunto de órdenes conocido, entonces los indicadores 1, 2, 10 y 12 de la ficha del taller dan los valores esperados | US-REP-005 | FR-REP-007, FR-TAL-050 | Integración |
| CP-TAL-50 | Dada una recepción en curso con cliente nuevo, cuando registro la unidad, entonces queda ligada al cliente y seleccionada en la recepción | US-TAL-001 | FR-TER-012, FR-AUT-011 | Integración |
| CP-TAL-51 | Dado que el cliente no firma, cuando registro el motivo, entonces la orden se abre con la marca "sin aceptación" | US-TAL-003 | FR-TAL-005, FR-TAL-006, FR-TAL-007, FR-TAL-008, FR-TAL-009 | Integración |
| CP-TAL-52 | Dada una cita para hoy, cuando llega el cliente, entonces la recepción se abre con los datos de la cita y la cita queda cumplida. Dada una cita cancelada, entonces exige motivo | US-TAL-024 | FR-TAL-001, FR-TAL-003 | Integración |
| CP-TAL-53 | Dado un técnico inactivo, entonces no aparece para asignar. Dada una lista de verificación por tipo de unidad, entonces la recepción de ese tipo la presenta | US-TAL-027 | FR-TAL-025, FR-TAL-026, FR-TAL-006, FR-TAL-051 | Integración |
| CP-TAL-54 | Dada una tableta de 768 de ancho, entonces las pantallas de recepción, diagnóstico y actividades son utilizables y permiten tomar fotografías | US-TAL-031 | FR-TAL-048 | Interfaz |
| CP-TAL-55 | Dado un hallazgo marcado como recomendación, entonces no entra al presupuesto obligatorio y queda en el expediente. Dado un mecánico no asignado, entonces no puede registrar | US-TAL-005 | FR-TAL-015, FR-TAL-016 | Integración |
| CP-TAL-56 | Dado un presupuesto enviado, cuando lo modifico, entonces se crea la versión siguiente y la anterior queda reemplazada | US-TAL-006 | FR-TAL-018, FR-TAL-019, FR-TAL-029 | Integración |
| CP-TAL-57 | Dado un presupuesto presentado, entonces la orden está Presupuestada, aparece en el tablero como pendiente de autorización y no admite surtido | US-TAL-007 | FR-TAL-018, FR-TAL-020 | Integración |
| CP-TAL-58 | Dado un rechazo total, entonces la orden pasa a Rechazada y no hay reservas | US-TAL-009 | FR-TAL-020, FR-TAL-023 | Integración |
| CP-TAL-59 | Dado un complementario rechazado, entonces sus líneas quedan como recomendación y el trabajo original continúa | US-TAL-017 | FR-TAL-022 | Integración |
| CP-TAL-60 | Dado un anticipo recibido para la orden, cuando se genera el documento comercial, entonces se aplica y reduce lo que queda por cobrar | US-TAL-030 | FR-TAL-024 | Integración |
| CP-TAL-61 | Dada una reasignación, entonces queda registrada con motivo y el mecánico anterior deja de ver la orden | US-TAL-010 | FR-TAL-025, FR-TAL-027 | Integración |
| CP-TAL-62 | Dada una bahía con otra orden en proceso, cuando la asigno, entonces el sistema avisa. Dada una fecha prometida, entonces el tablero alerta al vencer | US-TAL-011 | FR-TAL-026, FR-TAL-027 | Integración |
| CP-TAL-63 | Dada una solicitud, entonces el almacenista la ve con las cantidades reservadas por línea | US-TAL-012 | FR-TAL-030 | Integración |
| CP-TAL-64 | Dada la misma entrega enviada dos veces, entonces existe una sola salida | US-TAL-013 | FR-TAL-032, FR-INV-019 | Integración |
| CP-TAL-65 | Dada una devolución mayor a lo entregado, entonces se rechaza | US-TAL-015 | FR-TAL-033 | Integración |
| CP-TAL-66 | Dada una actividad iniciada a las 10:00 y terminada a las 11:30, entonces su tiempo real es 90 minutos y se compara con el estimado. Dada una incidencia, entonces aparece en las alertas del tablero | US-TAL-016 | FR-TAL-037, FR-TAL-038 | Integración |
| CP-TAL-67 | Dada una sustitución por un equivalente registrado que cuesta igual o menos, entonces no requiere nueva autorización del cliente; con precio mayor, sí | US-TAL-028 | FR-TAL-034 | Integración |
| CP-TAL-68 | Dada una línea autorizada sin existencia, entonces la orden está En espera de refacción; cuando se registra la entrada, entonces la pieza queda reservada y la orden vuelve a En proceso | US-TAL-029 | FR-TAL-035 | Integración |
| CP-TAL-69 | Dada una orden en control de calidad, cuando registro una prueba con resultado, entonces queda en la revisión con quién la hizo y cuándo | US-TAL-018 | FR-TAL-039 | Integración |
| CP-TAL-70 | Dado un resultado "no pasa", entonces la orden regresa a En proceso con motivo | US-TAL-019 | FR-TAL-039 | Integración |
| CP-TAL-71 | Dada una orden con piezas entregadas y no devueltas, entonces no se cancela hasta devolverlas o clasificarlas | US-TAL-026 | FR-TAL-014 | Integración |
| CP-TAL-72 | Dado un cliente con dos unidades y cinco órdenes, cuando abro su ficha, entonces veo las órdenes agrupadas por unidad con fecha, trabajos y total | US-TAL-022 | FR-TAL-010, FR-TER-009 | Integración |

### Importación de clientes y proveedores (SPEC-TER-001 §14.12)

Sus 19 casos y los criterios IMP-1 a IMP-7 están en la especificación, con numeración local; no tienen identificador `CP-` y no entran en los totales de §4. El caso 15 es el alta del mismo identificador fiscal a media aplicación: la carga falla completa; confirmada antes de aplicar, se resuelve por la regla 2 de §14.5. El caso 19 (medición con 50,000 filas) está pendiente. Pruebas por caso: `matriz-trazabilidad.md`.

## 3. Cobertura de las reglas de negocio

Cómo se verifica cada regla. "Escenario" = tiene criterio Gherkin. "Historia" = la cita una historia de E1 o E2 con casos propios. "Unitaria" = regla de E1 o E2 sin escenario ni caso propio: se cubre con una prueba unitaria de regla que debe definirse en la especificación antes de construir. "Posterior" = solo aplica a V1, V2 o módulos futuros.

| Regla | Cobertura | Casos o historias |
|---|---|---|
| BR-CORE-001 | Escenario | CP-CORE-01 |
| BR-CORE-002 | Escenario | CP-CORE-01, CP-CORE-02 |
| BR-CORE-003 | Escenario | CP-CORE-05 |
| BR-CORE-004 | Escenario | CP-CORE-03 |
| BR-CORE-005 | Historia | US-CORE-010, US-VEN-009 |
| BR-CORE-006 | Escenario | CP-CORE-06 |
| BR-CORE-007 | Historia | US-CORE-011 |
| BR-CORE-008 | Escenario | CP-CORE-07, CP-CORE-08 |
| BR-CORE-009 | Posterior | — |
| BR-CORE-010 | Historia | US-CORE-002, US-CORE-003, US-FIS-001 |
| BR-CORE-011 | Escenario | CP-CORE-03, CP-CORE-04 |
| BR-CORE-012 | Escenario | CP-CORE-05 |
| BR-CORE-013 | Historia | US-CORE-007 |
| BR-SYN-001 | Escenario | CP-SYN-01 |
| BR-SYN-002 | Escenario | CP-SYN-02 |
| BR-SYN-003 | Historia | US-SYN-002 |
| BR-SYN-004 | Historia | US-SYN-004 |
| BR-SYN-005 | Posterior | — |
| BR-SYN-006 | Posterior | — |
| BR-SYN-007 | Posterior | — |
| BR-TER-001 | Escenario | CP-TER-01 |
| BR-TER-002 | Historia | US-TER-003 |
| BR-TER-003 | Historia | US-TER-001 |
| BR-TER-004 | Escenario | CP-TER-02 |
| BR-TER-005 | Historia | US-TER-001 |
| BR-CAT-001 | Escenario | CP-CAT-02 |
| BR-CAT-002 | Escenario | CP-CAT-01 |
| BR-CAT-003 | Posterior | — |
| BR-CAT-004 | Historia | US-CAT-001 |
| BR-CAT-005 | Historia | US-CAT-001, US-CAT-006 |
| BR-CAT-006 | Historia | US-CAT-004 |
| BR-CAT-007 | Historia | US-CAT-004 |
| BR-AUT-001 | Escenario | CP-AUT-02 |
| BR-AUT-002 | Escenario | CP-AUT-03 |
| BR-AUT-003 | Escenario | CP-AUT-01 |
| BR-AUT-004 | Historia | US-AUT-002, US-AUT-003 |
| BR-AUT-005 | Escenario | CP-AUT-04 |
| BR-AUT-006 | Historia | US-AUT-005 |
| BR-AUT-007 | Historia | US-AUT-002 |
| BR-AUT-008 | Historia | US-VEN-007 (CP-VEN-54: servidor en IT-201; interfaz en IT-208) |
| BR-AUT-009 | Posterior | — |
| BR-INV-001 | Escenario | CP-INV-01 |
| BR-INV-002 | Escenario | CP-INV-02 |
| BR-INV-003 | Historia | US-INV-002, US-INV-003, US-COM-002 |
| BR-INV-004 | Escenario | CP-INV-03 |
| BR-INV-005 | Escenario | CP-INV-07 |
| BR-INV-006 | Escenario | CP-INV-06 |
| BR-INV-007 | Escenario | CP-INV-08 |
| BR-INV-008 | Escenario | CP-INV-09 |
| BR-INV-009 | Escenario | CP-INV-05 |
| BR-INV-010 | Historia | US-INV-004 |
| BR-INV-011 | Historia | US-INV-002 |
| BR-INV-012 | Historia | US-INV-004 |
| BR-COM-001 | Posterior | — |
| BR-COM-002 | Escenario | CP-COM-01 |
| BR-COM-003 | Historia | US-COM-003 |
| BR-COM-004 | Posterior | — |
| BR-COM-005 | Historia | US-COM-001, US-COM-002 |
| BR-VEN-001 | Historia | US-VEN-007 |
| BR-VEN-002 | Escenario | CP-VEN-06 |
| BR-VEN-003 | Escenario | CP-VEN-07 |
| BR-VEN-004 | Escenario | CP-VEN-01 |
| BR-VEN-005 | Escenario | CP-VEN-02 |
| BR-VEN-006 | Escenario | CP-VEN-03 |
| BR-VEN-007 | Escenario | CP-VEN-05 |
| BR-VEN-008 | Escenario | CP-VEN-04 |
| BR-VEN-009 | Escenario | CP-VEN-08 |
| BR-VEN-010 | Historia | US-VEN-010 |
| BR-VEN-011 | Escenario | CP-VEN-10 |
| BR-VEN-012 | Historia | US-VEN-011, US-TAL-030 |
| BR-VEN-013 | Escenario | CP-VEN-09 |
| BR-VEN-014 | Posterior | — |
| BR-POS-001 | Escenario | CP-POS-01 |
| BR-POS-002 | Escenario | CP-POS-03 |
| BR-POS-003 | Escenario | CP-POS-02 |
| BR-POS-004 | Historia | US-POS-005 |
| BR-POS-005 | Historia | US-POS-001 |
| BR-FIN-001 | Escenario | CP-FIN-02 |
| BR-FIN-002 | Escenario | CP-FIN-01 |
| BR-FIN-003 | Escenario | CP-FIN-03 |
| BR-FIN-004 | Historia | US-FIN-002 |
| BR-FIS-001 | Escenario | CP-FIS-02 |
| BR-FIS-002 | Escenario | CP-FIS-01 |
| BR-FIS-003 | Historia | US-FIS-005 |
| BR-FIS-004 | Escenario | CP-FIS-03 |
| BR-FIS-005 | Historia | US-FIS-001 |
| BR-CRM-001 | Posterior | — |
| BR-CRM-002 | Escenario | CP-CRM-01 |
| BR-CRM-003 | Historia | US-CRM-003 |
| BR-CRM-004 | Historia | US-TER-004, US-TAL-022 |
| BR-REP-001 | Historia | US-REP-001, US-REP-002, US-REP-003, US-REP-004, US-REP-005, US-TAL-025 |
| BR-TAL-001 | Historia | US-TAL-004 |
| BR-TAL-002 | Escenario | CP-TAL-03 |
| BR-TAL-003 | Escenario | CP-TAL-06 |
| BR-TAL-004 | Escenario | CP-TAL-04 |
| BR-TAL-005 | Escenario | CP-TAL-17 |
| BR-TAL-006 | Escenario | CP-TAL-05 |
| BR-TAL-007 | Escenario | CP-TAL-07 |
| BR-TAL-008 | Escenario | CP-TAL-08 |
| BR-TAL-009 | Escenario | CP-TAL-09 |
| BR-TAL-010 | Escenario | CP-TAL-10 |
| BR-TAL-011 | Escenario | CP-TAL-11 |
| BR-TAL-012 | Escenario | CP-TAL-12 |
| BR-TAL-013 | Escenario | CP-TAL-14 |
| BR-TAL-014 | Escenario | CP-TAL-15, CP-TAL-16 |
| BR-TAL-015 | Escenario | CP-TAL-20 |
| BR-TAL-016 | Historia | US-TAL-010, US-TAL-011 |
| BR-TAL-017 | Escenario | CP-TAL-19 |
| BR-TAL-018 | Escenario | CP-TAL-18 |
| BR-TAL-019 | Escenario | CP-TAL-13 |
| BR-TAL-020 | Escenario | CP-TAL-01, CP-TAL-02 |
| BR-TAL-021 | Historia | US-TAL-020 |

## 4. Resumen

- Casos que automatizan criterios: 73. Casos adicionales: 107. Total: 180.
- Escenarios entre módulos: ver `pruebas-integracion.md`. Pruebas de seguridad: ver `pruebas-seguridad.md`.
- Reglas de negocio (112): escenario: 65; historia: 37; posterior: 10.
