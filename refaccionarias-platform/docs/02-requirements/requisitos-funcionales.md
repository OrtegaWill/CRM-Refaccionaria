# Requisitos funcionales — núcleo y módulos generales

Fase 2 — 2026-11-29 — Estado del documento: borrador para aprobación

Los requisitos de localización y de giro (FIS, AUT, TAL) y el mapa de módulos futuros están en `requisitos-funcionales-giro.md`. La separación en dos archivos mantiene visible la frontera entre plataforma y giro.

## Cómo leer las tablas

- **Descripción**: redactada como comportamiento verificable. El objetivo de cada grupo se indica en su encabezado.
- **Actor**: ver `actores-usuarios.md`.
- **Reglas**: ver `reglas-negocio.md`.
- **Entrega**: E1 = flujo comercial en una sucursal; E2 = taller; V1 = primera versión comercial; V2 = segunda versión; FUT = evolución futura (DEC-036). La prioridad MoSCoW por entrega está en `07-backlog/prioridades.md`.
- **Dep.**: requisitos que deben existir antes.
- **Fuente**: capacidad de la línea base (CAP), brecha (G-), sección de un documento o decisión.
- **Estado**: CONFIRMADO = viene de las fuentes sin contradicción. PROPUESTO = requisito nuevo o dependiente de un supuesto de trabajo. PENDIENTE = no puede cerrarse sin dato del negocio. Ningún requisito está aprobado todavía por el dueño del producto.
- **UC**: caso de uso que contiene precondiciones, flujo principal, alternativos y excepciones (`casos-uso.md`). Los criterios de aceptación están en `criterios-aceptacion.md`.

## 1. CORE — Núcleo empresarial

Objetivo: dar a cualquier módulo organización, identidad, permisos, auditoría y configuración, sin conocer el giro.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-CORE-001 | Organización | Registrar la organización licenciataria como nivel superior que agrupa empresas | ACT-01 | BR-CORE-001 | E1 | — | DEC-040 | CONFIRMADO | UC-CORE-01 |
| FR-CORE-002 | Empresas | Alta y mantenimiento de empresas (razón social, datos generales, moneda, zona horaria) con historial de cambios | ACT-01 | BR-CORE-001 | E1 | 001 | CAP-001 | CONFIRMADO | UC-CORE-01 |
| FR-CORE-003 | Sucursales | Alta, edición, suspensión y baja de sucursales; una sucursal suspendida no registra operaciones nuevas y conserva su historia | ACT-01, ACT-02 | BR-CORE-005 | E1 | 002 | CAP-001 | CONFIRMADO | UC-CORE-01 |
| FR-CORE-004 | Usuarios | Crear, editar, bloquear y desactivar usuarios; asignarlos a empresas y sucursales | ACT-02 | BR-CORE-010 | E1 | 003 | CAP-002 | CONFIRMADO | UC-CORE-02 |
| FR-CORE-005 | Autenticación | Inicio de sesión con usuario y contraseña; política de contraseña configurable; bloqueo temporal tras intentos fallidos; cambio de contraseña obligatorio en el primer acceso | Todos | BR-CORE-010 | E1 | 004 | CAP-002 | CONFIRMADO | UC-CORE-03 |
| FR-CORE-006 | Sesiones | Historial de accesos; cierre de sesión; bloqueo de pantalla manual con reingreso rápido (sin bloqueo por inactividad, DEC-092); cierre remoto de sesiones por un administrador | Todos, ACT-02 | — | E1 | 005 | CAP-012, CAP-002 | CONFIRMADO | UC-CORE-03 |
| FR-CORE-007 | Roles | Roles configurables por empresa, creados a partir de una semilla; un usuario puede tener varios | ACT-02 | — | E1 | 004 | CAP-003 | CONFIRMADO | UC-CORE-02 |
| FR-CORE-008 | Permisos granulares | Permisos por módulo, recurso y operación, asignados con alcance de organización, empresa o sucursal, y con límites numéricos cuando aplica | ACT-02 | BR-CORE-003 | E1 | 007 | CAP-003, D-15 §2.4 | CONFIRMADO | UC-CORE-02 |
| FR-CORE-009 | Autorización de excepciones | Cuando una acción excede la política, solicitar autorización; un usuario con permiso la aprueba o rechaza en la misma terminal con sus credenciales o desde su sesión; se registra solicitante, autorizador, motivo, momento y documento | ACT-03, ACT-04 | BR-CORE-004, BR-CORE-011 | E1 | 008 | CAP-004 | CONFIRMADO | UC-CORE-04 |
| FR-CORE-010 | Bitácora | Registrar automáticamente altas, cambios y acciones sensibles con usuario, terminal, momento, entidad, acción y valores anterior y nuevo; consulta con filtros | ACT-16, ACT-02 | BR-CORE-003, BR-CORE-012 | E1 | 004 | CAP-005 | CONFIRMADO | UC-CORE-05 |
| FR-CORE-011 | Parámetros | Parámetros con valor por organización, empresa y sucursal; cada módulo declara los suyos y si admiten excepción por sucursal. Cambiar el valor de nivel organización exige alcance de organización (DEC-204, SC-022; pendiente de construir) | ACT-02 | BR-CORE-013 | E1 | 003 | CAP-006 | CONFIRMADO | UC-CORE-06 |
| FR-CORE-012 | Catálogos generales | Monedas, países y divisiones territoriales, formas de pago, motivos (cancelación, devolución, ajuste, pérdida) y tipos de documento, utilizables por cualquier módulo | ACT-02 | — | E1 | 002 | CAP-006, D-15 §3.1 | CONFIRMADO | UC-CORE-06 |
| FR-CORE-013 | Series de folios | Definir series por sucursal y tipo de documento; asignar el siguiente folio dentro de la transacción del documento | ACT-02, ACT-16 | BR-CORE-006 | E1 | 003 | CAP-009 | CONFIRMADO | UC-CORE-06 |
| FR-CORE-014 | Habilitación de módulos | Habilitar o deshabilitar módulos por empresa y sucursal; el sistema impide habilitar uno cuyas dependencias obligatorias no estén activas | ACT-01 | BR-CORE-008 | E1 | 003 | CAP-008 | CONFIRMADO | UC-CORE-07 |
| FR-CORE-015 | Deshabilitar sin pérdida | Al deshabilitar un módulo, sus datos siguen consultables desde los módulos que los referencian y no se permiten operaciones nuevas | ACT-01 | BR-CORE-008 | E1 | 014 | D-15 §3.2 | CONFIRMADO | UC-CORE-07 |
| FR-CORE-016 | Archivos adjuntos | Adjuntar archivos (fotografía, firma, PDF) a cualquier entidad, con tipo, autor y fecha; los archivos no se sobrescriben | Todos | BR-CORE-005 | E1 básico; E2 fotos y firmas | 004 | G-CORE-06, D-15 §3.1 | PROPUESTO | UC-CORE-08 |
| FR-CORE-017 | Notificaciones | Bandeja de avisos dentro de la aplicación, dirigidos a usuario o rol; los módulos publican avisos; los canales externos (correo, mensajería) se agregan como integraciones | ACT-16 | — | V1 | 004 | G-CORE-07, D-15 §3.1 | PROPUESTO | UC-CORE-08 |
| FR-CORE-018 | Aislamiento | Ningún usuario ve ni modifica datos de una empresa o sucursal a la que no está asignado | ACT-16 | BR-CORE-001, BR-CORE-002 | E1 | 008 | CAP-011 | CONFIRMADO | UC-CORE-03 |
| FR-CORE-019 | Licenciamiento | Registrar la licencia de la organización (módulos, número de sucursales y terminales, vigencia) y aplicarla al habilitar | ACT-01 | — | V1 | 014 | D-15 §3.2 A | PENDIENTE (DP-27) | — |
| FR-CORE-020 | Configuración versionada | Publicar la configuración como versión completa, con autor y fecha; poder consultar versiones anteriores | ACT-02 | BR-CORE-009 | V1 | 011 | CAP-007 | CONFIRMADO | — |
| FR-CORE-021 | Identidad global de operaciones | Asignar a cada operación un identificador global y sus datos de origen al crearla | ACT-16 | BR-CORE-007 | E1 | — | CAP-141 | CONFIRMADO | — |
| FR-CORE-022 | Tareas programadas | Ejecutar procesos periódicos declarados por los módulos (vencimientos, liberaciones, recordatorios) y registrar su resultado | ACT-16 | — | E1 | — | Implícito en CAP-059, CAP-084 | PROPUESTO | — |
| FR-CORE-023 | Respaldo y restauración | Respaldo automático programado, copia externa cifrada, estado del último respaldo visible para el administrador y procedimiento de restauración probado | ACT-17, ACT-16 | — | E1 | — | CAP-147 | CONFIRMADO | UC-CORE-09 |

## 2. SYN — Dispositivos y sincronización

Objetivo: controlar desde qué equipos se opera y mover datos entre sucursal y servicios centrales sin duplicar ni perder operaciones.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-SYN-001 | Registro de dispositivos | Catálogo de terminales por sucursal, con tipo (caja, mostrador, almacén, taller, administración; DEC-095) y estado (pendiente, activa, suspendida, revocada; SC-010) | ACT-02, ACT-17 | BR-SYN-003 | E1 | FR-CORE-003 | CAP-010 | CONFIRMADO | UC-SYN-01 |
| FR-SYN-002 | Enrolamiento | Enrolar una terminal con un código de un solo uso generado **en el servidor de la sucursal**, sin depender de servicios centrales | ACT-17, ACT-02 | BR-SYN-002 | E1 | 001 | CAP-010; resuelve C-17 | CONFIRMADO; la ejecución local es PROPUESTA (DEC-038) | UC-SYN-01 |
| FR-SYN-003 | Validación y bloqueo | Rechazar toda petición sin dispositivo activo de la sucursal; bloquear o revocar una terminal con efecto inmediato en la sucursal | ACT-16, ACT-02 | BR-SYN-001 | E1 | 002 | CAP-010 | CONFIRMADO | UC-SYN-01 |
| FR-SYN-004 | Dispositivo en la operación | Guardar usuario y dispositivo en cada venta, movimiento, corte y orden | ACT-16 | BR-CORE-007 | E1 | 003 | CAP-010 | CONFIRMADO | — |
| FR-SYN-005 | Estado de conexión | Mostrar en la terminal si hay conexión con el servidor de la sucursal y si la sucursal tiene conexión con los servicios centrales | ACT-16 | — | E1 | — | CAP-140 | CONFIRMADO | — |
| FR-SYN-006 | Bandeja de salida | Toda operación sincronizable deja un evento en la bandeja de salida dentro de la misma transacción | ACT-16 | BR-SYN-004 | E1 (se escribe; el envío está apagado) | FR-CORE-021 | CAP-141 | CONFIRMADO | — |
| FR-SYN-007 | Envío | Enviar los eventos pendientes al nivel central en orden, con reintentos y sin duplicar | ACT-16 | BR-SYN-004 | V1 | 006 | CAP-141 | CONFIRMADO | UC-SYN-02 |
| FR-SYN-008 | Recepción | Recibir eventos de forma idempotente; lo que no puede aplicarse va a una cola de revisión visible | ACT-16, ACT-01 | BR-SYN-004 | V1 | 007 | CAP-141 | CONFIRMADO | UC-SYN-02 |
| FR-SYN-009 | Autoridad y conflictos | Aplicar las reglas de dueño del dato; registrar y permitir resolver los conflictos con auditoría | ACT-01 | BR-SYN-005 | V1 | 008 | CAP-142 | CONFIRMADO | UC-SYN-02 |
| FR-SYN-010 | Distribución | Distribuir catálogos, precios y configuración del nivel central a las sucursales por versión completa | ACT-16 | BR-CORE-009 | V1 | 008 | CAP-007 | CONFIRMADO | UC-SYN-03 |
| FR-SYN-011 | Carga inicial | Preparar una sucursal nueva con su configuración y catálogos antes de operar | ACT-17 | — | V1 | 010 | CAP-145 | CONFIRMADO | UC-SYN-03 |
| FR-SYN-012 | Monitoreo | Ver por sucursal: última conexión, versión, eventos pendientes y errores; distinguir sin conexión, atrasada y con error | ACT-01 | — | V1 | 007 | CAP-144 | CONFIRMADO | — |
| FR-SYN-013 | Operación sin servidor local | Permitir a una terminal seguir vendiendo sin servidor de sucursal, con folio provisional reconciliable | ACT-06 | BR-SYN-006 | V2 | 008 | CAP-143 | CONFIRMADO; alcance V2 (DEC-038) | — |
| FR-SYN-014 | Modo emergencia | Operar contra el nivel central cuando cae el servidor de la sucursal | — | — | V2 | 009 | CAP-146 | CONFIRMADO; entra a V2 por DEC-093 y ADR-015 (Aceptado, DEC-243; SPEC-SYN-005). Antes: CONTRADICTORIO (C-05), fuera del producto comprometido (SC-036) | — |
| FR-SYN-015 | Consola central | Aplicación central para administrar organización, empresas, sucursales, catálogos y configuración, y consultar información consolidada | ACT-01, ACT-13 | BR-REP-001 | V1 | 008 | CAP-148, D-01 §6 | CONFIRMADO; tecnología PROPUESTA (DEC-037) | — |

## 3. TER — Terceros (clientes y proveedores)

Objetivo: una sola ficha por persona o empresa con la que se tiene relación, usada por ventas, compras, CRM, finanzas y taller.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TER-001 | Tercero único con roles | Registrar personas y empresas una sola vez y asignarles uno o más roles: cliente, proveedor, prospecto | ACT-05, ACT-08, ACT-09, ACT-10 | BR-TER-001 | E1 | FR-CORE-002 | CAP-080, CAP-070, D-15 §3.2 C | PROPUESTO (la entidad común) | UC-TER-01 |
| FR-TER-002 | Datos generales y clasificación | Tipo de persona, nombre o razón social, nombre comercial, clasificación de cliente (mostrador, taller, flotilla, mayoreo, distribuidor; lista configurable), estado | ACT-05, ACT-09 | — | E1 | 001 | CAP-080 | CONFIRMADO | UC-TER-01 |
| FR-TER-003 | Contactos | Varios contactos por tercero, con puesto, teléfonos, correo y preferencias de contacto | ACT-05, ACT-10 | — | E1 | 001 | CAP-070, D-15 §3.2 C | CONFIRMADO | UC-TER-01 |
| FR-TER-004 | Direcciones | Varias direcciones por tercero, con tipo (fiscal, entrega, cobranza) | ACT-05, ACT-09 | — | E1 | 001 | CAP-070 | CONFIRMADO | UC-TER-01 |
| FR-TER-005 | Identificación fiscal | Identificador fiscal y datos fiscales básicos; el detalle que exige cada país lo aporta el módulo de localización | ACT-09 | BR-TER-001 | E1 | 001 | CAP-110 | CONFIRMADO | UC-TER-01 |
| FR-TER-006 | Condiciones comerciales de cliente | Lista de precios, porcentaje de descuento con vigencia y tope, vendedor asignado | ACT-09, ACT-02 | BR-VEN-005 | E1 | 001, FR-CAT-007 | CAP-045, CAP-040 | CONFIRMADO | UC-TER-02 |
| FR-TER-007 | Condiciones de proveedor | Condiciones de pago, plazo de entrega, moneda | ACT-08 | — | E1 | 001 | CAP-070 | CONFIRMADO | UC-TER-02 |
| FR-TER-008 | Duplicados | Advertir posibles duplicados al capturar (identificador fiscal, teléfono, nombre parecido) y permitir fusionar dos fichas conservando el historial de ambas | ACT-09 | BR-TER-001 | E1 advertencia; V1 fusión | 001 | D-15 §7 (6) | PROPUESTO | UC-TER-03 |
| FR-TER-009 | Vista única del tercero | Consultar en una pantalla sus operaciones de todos los módulos activos: cotizaciones, ventas, devoluciones, facturas, saldo, órdenes de servicio, actividades. Con un módulo deshabilitado, su sección se sigue consultando en solo lectura (DEC-204, SC-022; pendiente de construir) | ACT-05, ACT-09, ACT-10 | BR-CRM-004 | E1; crece con cada módulo | 001 | CAP-081 | CONFIRMADO | UC-TER-04 |
| FR-TER-010 | Documentos del tercero | Adjuntar documentos (constancia fiscal, contrato, identificación) | ACT-09 | — | E1 | FR-CORE-016 | D-15 §3.2 C | PROPUESTO | — |
| FR-TER-011 | Inactivar y bloquear | Inactivar un tercero o bloquearlo para ventas o para compras, con motivo | ACT-09 | BR-TER-002 | E1 | 001 | D-01 §7.7 | CONFIRMADO | UC-TER-02 |
| FR-TER-012 | Unidades del cliente | Registrar los bienes del cliente que la empresa atiende (vehículo, maquinaria, equipo): identificador, tipo, descripción, propietario actual; cambio de propietario con historial | ACT-05, ACT-10 | BR-TER-004 | E1 básico y cambio de propietario (adelantado, DEC-194, SC-017); E2 completo | 001 | CAP-082, DEC-054 | CONFIRMADO | UC-TER-05 |
| FR-TER-013 | Público en general | Disponer de un cliente genérico por empresa para ventas sin identificar | ACT-16 | BR-TER-005 | E1 | 001 | D-07 | CONFIRMADO | — |

## 4. CAT — Catálogo comercial

Objetivo: describir lo que la empresa vende y compra —productos, servicios y conceptos— y a qué precio.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-CAT-001 | Productos | Alta y mantenimiento: código interno, nombre, marca, categoría, unidad, costo de referencia, estado (activo, descontinuado, sustituido) | ACT-02, ACT-08 | BR-CAT-001, BR-CAT-004 | E1 | FR-CORE-002 | CAP-022 | CONFIRMADO | UC-CAT-01 |
| FR-CAT-002 | Atributos ampliados | Descripción detallada, presentación, peso, dimensiones, imágenes y documentos | ACT-02 | — | E1 imágenes; V1 resto | 001 | CAP-023 | CONFIRMADO | UC-CAT-01 |
| FR-CAT-003 | Códigos | Varios códigos de barras y códigos secundarios por producto; ninguno se repite dentro de la empresa | ACT-02 | BR-CAT-001 | E1 | 001 | CAP-022, CAP-023 | CONFIRMADO | UC-CAT-01 |
| FR-CAT-004 | Servicios | Registrar servicios (mano de obra y otros) como conceptos vendibles con precio, precio mínimo y duración estimada, sin existencias | ACT-02 | BR-CAT-005 | E1 modelo; E2 uso | 001 | CAP-125 | CONFIRMADO | UC-CAT-01 |
| FR-CAT-005 | Clasificaciones | Categorías jerárquicas, marcas y unidades de medida con conversiones | ACT-02 | — | E1 | — | CAP-022, D-15 §3.2 D | CONFIRMADO | UC-CAT-01 |
| FR-CAT-006 | Atributos configurables | Definir atributos adicionales por categoría sin cambiar el esquema | ACT-02 | — | V1 | 005 | D-15 §3.2 D | PROPUESTO | — |
| FR-CAT-007 | Listas de precios | Listas por tipo de cliente y listas especiales; precio por producto y lista | ACT-02 | BR-CAT-002 | E1 | 001 | CAP-040 | CONFIRMADO | UC-CAT-02 |
| FR-CAT-008 | Impuestos | Asignar a cada concepto su tratamiento de impuestos; expresar precios con impuesto incluido o desglosado según la empresa | ACT-02 | BR-CAT-006, BR-CAT-007 | E1 | 001 | CAP-041 | CONFIRMADO | UC-CAT-02 |
| FR-CAT-009 | Vigencia de precios | Cada precio tiene vigencia; un cambio crea una versión nueva y no altera documentos existentes | ACT-02 | BR-CAT-002 | E1 | 007 | CAP-042 | CONFIRMADO | UC-CAT-02 |
| FR-CAT-010 | Precios por sucursal | Permitir precio distinto por sucursal dentro de los límites de la empresa | ACT-02, ACT-03 | BR-CAT-003 | V2 | 007 | CAP-043 | CONFIRMADO | — |
| FR-CAT-011 | Margen mínimo | Definir margen mínimo por producto o categoría | ACT-02 | BR-VEN-006 | E1 | 001 | CAP-044 | CONFIRMADO; valores PENDIENTES (DP-26) | UC-CAT-02 |
| FR-CAT-012 | Promociones | Promociones con vigencia por producto o categoría | ACT-02 | BR-VEN-004 | V1 | 007 | CAP-046 | CONFIRMADO | — |
| FR-CAT-013 | Importación masiva | Importar productos y precios desde hoja de cálculo, con validación previa, reporte de errores y sin duplicar | ACT-02, ACT-17 | BR-CAT-001 | E1 | 001 | CAP-030 | CONFIRMADO | UC-CAT-03 |
| FR-CAT-014 | Historial | Consultar el historial de cambios de un producto, de sus costos y de sus precios | ACT-02, ACT-08 | — | E1 | FR-CORE-010 | CAP-031 | CONFIRMADO | — |
| FR-CAT-015 | Equivalencias | Relacionar productos equivalentes o sustitutos, con dirección | ACT-02 | — | E1 | 001 | D-15 §3.2 D | CONFIRMADO en su forma automotriz (FR-AUT-005); general PROPUESTO | — |
| FR-CAT-016 | Búsqueda | Buscar por texto, código interno, código de barras y códigos secundarios | Todos | — | E1 | 003 | CAP-027 (base general) | CONFIRMADO | UC-VEN-01 |
| FR-CAT-017 | Conceptos comerciales | Registrar conceptos que no son producto ni servicio propio: flete, cargo por diagnóstico, servicio de un tercero | ACT-02 | BR-CAT-005 | E2 | 001 | D-15 §3.2 D | PROPUESTO | — |

## 5. INV — Inventarios

Objetivo: saber cuánto hay, dónde y a qué costo, con movimientos que nunca se pierden ni se duplican.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-INV-001 | Almacenes y ubicaciones | Almacenes por sucursal y ubicaciones jerárquicas (zona, pasillo, anaquel, nivel, posición); ubicación por producto | ACT-02, ACT-07 | — | E1 | FR-CORE-003 | CAP-053, CAP-001 | CONFIRMADO | UC-INV-01 |
| FR-INV-002 | Movimientos inmutables | Registrar cada entrada y salida como movimiento con producto, almacén, cantidad, costo, documento de origen, usuario y terminal | ACT-16, ACT-07 | BR-INV-001, BR-INV-003 | E1 | 001, FR-CAT-001 | CAP-050 | CONFIRMADO | UC-INV-02 |
| FR-INV-003 | Tipos de movimiento | Entrada por compra, traspaso, devolución de cliente y devolución de taller; salida por venta, traspaso, merma, devolución a proveedor y consumo de orden de servicio; ajuste por conteo | ACT-16 | BR-INV-003 | E1; tipos de taller en E2 | 002 | CAP-051 | CONFIRMADO; los tipos de taller son PROPUESTOS | — |
| FR-INV-004 | Saldos | Consultar por producto y almacén: existencia, reservado, disponible y en tránsito | Todos | BR-INV-002, BR-INV-004 | E1 | 002 | CAP-052 | CONFIRMADO | UC-INV-02 |
| FR-INV-005 | Reconciliación | Verificar que el saldo coincide con la suma de movimientos y reportar diferencias | ACT-16, ACT-02 | BR-INV-002 | E1 | 004 | D-05 §6 | CONFIRMADO | — |
| FR-INV-006 | Reservas por documento | Reservar cantidad a nombre de una línea de un documento (apartado, pedido, orden de servicio), con vigencia opcional; consultar quién tiene reservado qué | ACT-16, ACT-05 | BR-INV-004, BR-INV-010 | E1 | 004 | CAP-059, CAP-062 | CONFIRMADO; la reserva genérica por documento es PROPUESTA | UC-INV-03 |
| FR-INV-007 | Liberación de reservas | Liberar reservas vencidas automáticamente y manualmente con permiso | ACT-16, ACT-07 | BR-INV-012 | E1 | 006 | CAP-059 | CONFIRMADO | UC-INV-03 |
| FR-INV-008 | Mínimos y máximos | Mínimo, máximo y punto de reorden por producto y almacén; alerta al cruzar el mínimo | ACT-07, ACT-08 | — | E1 | 004 | CAP-054 | CONFIRMADO | — |
| FR-INV-009 | Conteo físico | Conteo ciego por zona, completo o cíclico; captura, comparación y diferencias | ACT-07, ACT-04 | BR-INV-005 | E1 | 004 | CAP-055 | CONFIRMADO | UC-INV-04 |
| FR-INV-010 | Ajustes y mermas | Registrar ajuste o merma con motivo y autorización; genera movimiento compensatorio | ACT-07, ACT-03 | BR-INV-001, BR-INV-005 | E1 | 002, FR-CORE-009 | CAP-050, CAP-051 | CONFIRMADO | UC-INV-04 |
| FR-INV-011 | Kardex | Consultar los movimientos de un producto por almacén y periodo, con saldo acumulado | ACT-07, ACT-02 | — | E1 | 002 | CAP-056 | CONFIRMADO | — |
| FR-INV-012 | Costo y valuación | Calcular costo promedio ponderado en cada entrada; valuar el inventario a una fecha | ACT-16, ACT-09 | BR-INV-008 | E1 | 002 | CAP-057, DEC-045 | CONFIRMADO | — |
| FR-INV-013 | Traspasos | Traspaso entre almacenes o sucursales con folio y estados: solicitado, autorizado, enviado, recibido parcial o total, cerrado; registrar faltantes y daños | ACT-07, ACT-03 | BR-INV-007 | E1 entre almacenes de la sucursal; V1 entre sucursales | 002 | CAP-058 | CONFIRMADO; estados unificados PROPUESTOS (C-08) | UC-INV-05 |
| FR-INV-014 | Existencia negativa | Si el parámetro de la sucursal lo permite, autorizar una salida sin existencia; listar negativos pendientes; regularizar al registrar la entrada | ACT-03 | BR-INV-006 | E1 | 002 | CAP-061, DEC-044 | CONFIRMADO | UC-INV-06 |
| FR-INV-015 | Rotación | Listar productos sin movimiento y de baja rotación en un periodo | ACT-08, ACT-03 | — | E1 | 002 | CAP-060 | CONFIRMADO | — |
| FR-INV-016 | Existencia en red | Consultar existencia en otras sucursales y ofrecer traspaso con tiempo estimado | ACT-05 | BR-AUT-006 | V1 | FR-SYN-008 | CAP-063 | CONFIRMADO | — |
| FR-INV-017 | No duplicar movimientos | Rechazar un segundo movimiento del mismo tipo para la misma línea de documento y devolver el existente | ACT-16 | BR-INV-009 | E1 | 002 | D-15 §7 (15) | PROPUESTO | UC-INV-02 |
| FR-INV-018 | Lotes y series | Controlar lote o número de serie por producto cuando el giro lo requiera | ACT-07 | — | V2 | 002 | D-15 §3.2 F | PROPUESTO; no hay evidencia de necesidad en el primer escenario | — |
| FR-INV-019 | Movimientos para órdenes de servicio | Ofrecer a otros módulos las operaciones de salida por consumo y entrada por devolución referidas a la línea de un documento de origen | ACT-16 | BR-INV-003, BR-INV-009 | E2 | 006, 017 | CAP-062 | CONFIRMADO (DEC-050) | UC-TAL-06 |
| FR-INV-020 | Pronóstico | Sugerir compras con base en la demanda histórica | ACT-08 | — | FUT | 015 | CAP-060 | CONFIRMADO | — |

## 6. COM — Compras

Objetivo: abastecer a tiempo, al mejor costo conocido, con entradas de inventario confiables.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-COM-001 | Productos por proveedor | Código y costo del producto con cada proveedor; proveedor principal y alternos | ACT-08 | — | E1 | FR-TER-007, FR-CAT-001 | CAP-071 | CONFIRMADO | UC-COM-01 |
| FR-COM-002 | Compra directa | Registrar una compra con folio, proveedor, documento del proveedor y líneas; al recibir, genera entradas | ACT-08, ACT-07 | BR-COM-005, BR-INV-003 | E1 | 001, FR-INV-002 | CAP-072 | CONFIRMADO | UC-COM-01 |
| FR-COM-003 | Recepción parcial | Recibir total o parcialmente; registrar diferencias, dañados y pendiente de entrega | ACT-07 | BR-COM-002 | E1 | 002 | CAP-074 | CONFIRMADO | UC-COM-01 |
| FR-COM-004 | Devolución a proveedor | Devolver mercancía con referencia a la recepción; genera salida y saldo a favor | ACT-08, ACT-07 | BR-COM-003 | E1 | 003 | CAP-075 | CONFIRMADO | UC-COM-02 |
| FR-COM-005 | Costos adicionales | Agregar fletes y otros costos a la compra y distribuirlos en el costo de los productos | ACT-08 | BR-COM-005 | V1 | 002 | CAP-075 | CONFIRMADO | — |
| FR-COM-006 | Requisiciones | Solicitar compra desde una sucursal o un área, con estado y seguimiento | ACT-07, ACT-03 | — | V1 | 001 | CAP-073 | CONFIRMADO | UC-COM-03 |
| FR-COM-007 | Cotizaciones de proveedor | Registrar cotizaciones de varios proveedores y compararlas por costo y plazo | ACT-08 | — | V1 | 006 | CAP-073 | CONFIRMADO | UC-COM-03 |
| FR-COM-008 | Orden de compra | Orden con autorización según monto y rol; envío al proveedor; seguimiento de pendientes | ACT-08, ACT-03 | BR-COM-004 | V1 | 007 | CAP-074 | CONFIRMADO | UC-COM-03 |
| FR-COM-009 | Sugerencia de resurtido | Proponer cantidades a comprar o traspasar según mínimos, máximos, rotación y plazo de entrega | ACT-08 | — | E1 por mínimos y máximos; V1 completa | FR-INV-008 | CAP-076 | CONFIRMADO | — |
| FR-COM-010 | Historial de costos y listas | Historial de precio de compra por proveedor, margen sugerido e importación de listas de proveedor | ACT-08 | — | E1 historial; V1 margen sugerido e importación de listas (DEC-194, SC-017) | 001 | CAP-047 | CONFIRMADO | — |
| FR-COM-011 | Compra centralizada | Comprar para la bodega central y distribuir por traspaso | ACT-08 | BR-COM-001 | V1 | 008, FR-INV-013 | CAP-077 | CONFIRMADO | — |
| FR-COM-012 | Evaluación de proveedores | Medir cumplimiento y tiempos de entrega | ACT-08 | — | V2 | 003 | CAP-078 | CONFIRMADO | — |
| FR-COM-013 | Compra dirigida | Comprar un producto para un pedido o una orden de servicio concretos y reservarlo al recibirlo | ACT-08 | BR-INV-004 | V1 | 002, FR-INV-006 | G-TAL-05, análisis | PROPUESTO | — |

## 7. VEN — Ventas

Objetivo: convertir una solicitud en un documento comercial correcto, con precio, descuento, existencia y cobro bajo control.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-VEN-001 | Cotización | Crear cotización con folio, cliente, líneas, vigencia y precio firme; imprimir o enviar | ACT-05, ACT-10 | BR-VEN-001 | E1 | FR-CAT-007, FR-TER-001 | CAP-103, DEC-047 | CONFIRMADO; entrega PROPUESTA | UC-VEN-02 |
| FR-VEN-002 | Conversión de cotización | Convertir una cotización vigente en venta o pedido, total o parcialmente, sin recapturar | ACT-05 | BR-VEN-002 | E1 a venta; V1 a pedido | 001 | CAP-103 | CONFIRMADO | UC-VEN-02 |
| FR-VEN-003 | Estados de la cotización | Abierta, convertida, vencida, perdida (con motivo); vencimiento automático | ACT-05, ACT-16 | BR-CRM-003 | E1 | 001 | D-01 §7.8, G-CRM-07 | CONFIRMADO; el motivo de pérdida es PROPUESTO | UC-VEN-02 |
| FR-VEN-004 | Documento de venta | Documento con cliente, líneas de producto, servicio o concepto, impuestos y totales, que guarda copia de los datos al confirmarse | ACT-05, ACT-06 | BR-VEN-007 | E1 | FR-CAT-001 | CAP-095 | CONFIRMADO | UC-VEN-01 |
| FR-VEN-005 | Confirmación atómica | Confirmar venta, pagos y movimientos de inventario en una sola operación indivisible e idempotente | ACT-16 | BR-VEN-008, BR-INV-009 | E1 | 004, FR-INV-002 | CAP-095 | CONFIRMADO | UC-VEN-01 |
| FR-VEN-006 | Faltantes | Validar existencia antes de confirmar; ante un faltante, ofrecer venta parcial, traspaso o anticipo | ACT-05 | BR-VEN-003 | E1 parcial; traspaso y anticipo con sus módulos | 004, FR-INV-004 | CAP-092 | CONFIRMADO | UC-VEN-01 |
| FR-VEN-007 | Precio y descuento automáticos | Tomar el precio de la lista del cliente y aplicar el mayor descuento vigente entre los aplicables | ACT-16 | BR-VEN-004, BR-VEN-005 | E1 | 004, 019 | CAP-045 | CONFIRMADO | UC-VEN-01 |
| FR-VEN-008 | Excepciones de precio | Descuento manual dentro del límite del rol; precio distinto al de lista o por debajo del margen mínimo con motivo y autorización | ACT-05, ACT-04 | BR-VEN-005, BR-VEN-006 | E1 | 007, FR-CORE-009 | CAP-093, CAP-044 | CONFIRMADO | UC-VEN-03 |
| FR-VEN-009 | Cancelación | Cancelar una venta con autorización y motivo; revierte inventario y pagos | ACT-06, ACT-04 | BR-VEN-009 | E1 | 005 | CAP-098 | CONFIRMADO | UC-VEN-04 |
| FR-VEN-010 | Devolución y cambio | Devolución total o parcial por folio, con reingreso a inventario cuando procede, reembolso o saldo a favor; cambio por otro producto | ACT-06, ACT-04 | BR-VEN-010, BR-VEN-013 | E1 | 005 | CAP-099 | CONFIRMADO; política PENDIENTE (DP-20) | UC-VEN-05 |
| FR-VEN-011 | Pedidos | Pedido de cliente con fecha prometida, surtido parcial, piezas por conseguir y aviso de disponibilidad | ACT-05 | BR-INV-010 | V1 | 004, FR-INV-006 | CAP-104 | CONFIRMADO | UC-VEN-06 |
| FR-VEN-012 | Apartados | Apartar mercancía con vigencia y anticipo opcional; entregar o liberar | ACT-05 | BR-INV-010, BR-INV-012 | V1 | 013, FR-INV-006 | CAP-059 | CONFIRMADO | UC-VEN-06 |
| FR-VEN-013 | Anticipos | Recibir un anticipo ligado a un cliente y a un documento de origen; aplicarlo a una venta; devolverlo con autorización | ACT-06, ACT-04 | BR-VEN-012 | E2 | 004, FR-POS-004 | G-ERP-05, DEC-051 | CONFIRMADO | UC-VEN-07 |
| FR-VEN-014 | Líneas surtidas por origen | Admitir documentos de venta generados por otro módulo cuyas líneas ya fueron surtidas y no deben mover inventario | ACT-16 | BR-VEN-011 | E1 en el modelo; E2 en uso | 004 | DEC-050 | CONFIRMADO | UC-TAL-09 |
| FR-VEN-015 | Documento de origen | Guardar en el documento de venta una referencia genérica al documento que lo originó (cotización, pedido, orden de servicio) | ACT-16 | BR-TAL-012 | E1 | 004 | Análisis | PROPUESTO | — |
| FR-VEN-016 | Venta a crédito | Vender a crédito a un cliente con línea disponible; genera el documento por cobrar | ACT-05, ACT-06 | BR-FIN-002 | E1 | 005, FR-FIN-001 | CAP-094, DEC-046 | CONFIRMADO | UC-VEN-01 |
| FR-VEN-017 | Flotillas | Registrar la unidad en cada consumo de un cliente de flotilla | ACT-05 | BR-VEN-014 | V2 | 016, FR-TER-012 | CAP-086 | CONFIRMADO | — |
| FR-VEN-019 | Reglas de descuento | Definir descuentos por cliente, producto, categoría, volumen y promoción, con vigencia y tope | ACT-02 | BR-VEN-004 | E1 cliente y manual; V1 resto | FR-CAT-007 | CAP-045 | CONFIRMADO | UC-CAT-02 |

FR-VEN-018 no se usa (la venta en espera es FR-POS-003).

## 8. POS — Punto de venta y caja

Objetivo: cobrar rápido y cuadrar el dinero de cada turno.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-POS-001 | Turno de caja | Definir cajas por sucursal; abrir turno con fondo inicial, identificando caja, terminal y usuario | ACT-06 | BR-POS-001, BR-POS-005 | E1 | FR-SYN-003 | CAP-090, CAP-001 | CONFIRMADO | UC-POS-01 |
| FR-POS-002 | Captura de mostrador | Agregar líneas por búsqueda o lector, cambiar cantidades, asociar cliente, quitar líneas y confirmar | ACT-05, ACT-06 | — | E1 | FR-VEN-004 | CAP-091 | CONFIRMADO | UC-VEN-01 |
| FR-POS-003 | Venta en espera | Dejar una venta en espera y recuperarla | ACT-05, ACT-06 | — | E1 | 002 | CAP-097 | CONFIRMADO | UC-VEN-01 |
| FR-POS-004 | Cobro | Cobrar en efectivo con cálculo de cambio, tarjeta, transferencia, mixto y a crédito; cada pago tiene estado; el electrónico exige referencia de confirmación | ACT-06 | BR-POS-002 | E1 | 001 | CAP-094, DEC-053 | CONFIRMADO | UC-POS-02 |
| FR-POS-005 | Comprobante | Emitir comprobante impreso o digital; reimprimir con marca de copia; consultar comprobantes anteriores | ACT-06 | — | E1 | 004 | CAP-096 | CONFIRMADO | UC-POS-02 |
| FR-POS-006 | Movimientos de caja | Registrar entradas, salidas y retiros de efectivo con motivo | ACT-06, ACT-04 | — | E1 | 001 | CAP-100 | CONFIRMADO | UC-POS-03 |
| FR-POS-007 | Arqueo y corte | Arqueo en cualquier momento; corte de turno con conteo declarado, comparación y registro de diferencias | ACT-06, ACT-04 | BR-POS-003 | E1 | 006 | CAP-100 | CONFIRMADO | UC-POS-03 |
| FR-POS-008 | Reapertura | Reabrir un turno cerrado con autorización y auditoría | ACT-03 | BR-POS-004 | E1 | 007 | CAP-100 | CONFIRMADO | UC-POS-03 |
| FR-POS-009 | Atajos de teclado | Atajos para buscar, cotizar, cobrar y facturar. `F4` consulta precio; cotizar y facturar, fuera de las teclas reservadas (DEC-194, SC-018) | ACT-05, ACT-06 | — | E1 | 002 | CAP-102 | CONFIRMADO | — |
| FR-POS-010 | Periféricos | Impresora de comprobantes, lector de códigos y cajón; terminal bancaria sin integración (se captura la referencia) | ACT-06 | — | E1 | 004 | CAP-106, DEC-053 | CONFIRMADO | — |
| FR-POS-011 | Cobro de documentos de otros orígenes | Cobrar en caja un documento generado por una orden de servicio, un abono a cuenta o un anticipo, sin recapturar | ACT-06 | BR-TAL-010 | E1 abonos; E2 órdenes y anticipos | 004, FR-VEN-014 | CAP-105 | CONFIRMADO | UC-POS-02 |
| FR-POS-012 | Vendedor y cajero separados | Permitir que un vendedor deje el documento listo y un cajero lo cobre desde una lista de pendientes | ACT-05, ACT-06 | — | E1 | 002 | D-01 §8.3 | PENDIENTE (DP-08): depende de cómo opera el cliente | UC-POS-02 |
| FR-POS-013 | Equipo dedicado | Operar en equipo dedicado en modo quiosco | ACT-06 | — | FUT | — | CAP-172 | CONFIRMADO | — |

## 9. FIN — Finanzas operativas

Objetivo: controlar lo que se debe cobrar, lo que se debe pagar y el dinero, sin pretender ser contabilidad.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-FIN-001 | Línea de crédito | Asignar a un cliente límite y plazo de crédito, válidos para toda la empresa; ver crédito disponible | ACT-09 | BR-FIN-001 | E1 | FR-TER-001 | CAP-084 | CONFIRMADO | UC-FIN-01 |
| FR-FIN-002 | Bloqueo de crédito | Impedir ventas a crédito por límite excedido o saldo vencido; permitir excepción autorizada | ACT-16, ACT-03 | BR-FIN-002 | E1 | 001 | CAP-084 | CONFIRMADO | UC-FIN-01 |
| FR-FIN-003 | Documentos por cobrar | Generar un documento por cobrar por cada venta a crédito, con vencimiento y saldo | ACT-16 | BR-FIN-004 | E1 | 001, FR-VEN-016 | CAP-085 | CONFIRMADO | UC-FIN-02 |
| FR-FIN-004 | Abonos | Registrar abonos en caja o en administración y aplicarlos a documentos | ACT-06, ACT-09 | BR-FIN-003 | E1 | 003 | CAP-085 | CONFIRMADO | UC-FIN-02 |
| FR-FIN-005 | Estado de cuenta y antigüedad | Estado de cuenta por cliente y antigüedad de saldos por rangos | ACT-09 | BR-FIN-004 | E1 estado de cuenta; V1 antigüedad (DEC-194, SC-017) | 003 | CAP-085 | CONFIRMADO | — |
| FR-FIN-006 | Cobranza | Registrar gestiones de cobranza y compromisos de pago | ACT-09 | BR-CRM-002 | V1 | 005 | CAP-085 | CONFIRMADO | — |
| FR-FIN-007 | Documentos por pagar | Generar documentos por pagar desde el documento del proveedor ligado a recepciones, con vencimiento | ACT-09 | BR-FIN-004 | V1 | FR-COM-002 | D-01 §7.9, G-ERP-03 | CONFIRMADO | UC-FIN-03 |
| FR-FIN-008 | Pagos a proveedores | Programar y registrar pagos y aplicarlos a documentos; aplicar saldos a favor por devoluciones | ACT-09 | BR-FIN-003 | V1 | 007 | D-01 §7.9 | CONFIRMADO | UC-FIN-03 |
| FR-FIN-009 | Tesorería | Registrar ingresos, egresos y depósitos por cuenta (caja general, banco) | ACT-09 | — | V1 | — | CAP-101 | CONFIRMADO | — |
| FR-FIN-010 | Consolidación y conciliación | Consolidar cortes de caja y conciliar pagos electrónicos y depósitos contra lo registrado | ACT-09 | — | V1 | 009, FR-POS-007 | CAP-101 | CONFIRMADO | — |
| FR-FIN-011 | Saldo de anticipos | Llevar el saldo de anticipos recibidos por cliente y documento | ACT-16, ACT-09 | BR-VEN-012 | E2 | FR-VEN-013 | G-ERP-05 | PROPUESTO | UC-VEN-07 |
| FR-FIN-012 | Saldos a favor | Registrar el saldo a favor de un cliente por devolución y aplicarlo a compras posteriores | ACT-06, ACT-09 | BR-FIN-004 | E1 | FR-VEN-010 | D-01 §8.5 | CONFIRMADO | UC-VEN-05 |

## 10. CRM — Relación con clientes

Objetivo: que ningún compromiso con un cliente dependa de la memoria de una persona. Funciona solo con TER; sus vínculos con ventas y taller son opcionales.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-CRM-001 | Interacciones | Registrar notas, llamadas, visitas y mensajes sobre un tercero, con fecha, autor y contacto | ACT-05, ACT-10, ACT-09 | BR-CRM-002 | E1 | FR-TER-001 | CAP-083 | CONFIRMADO | UC-CRM-01 |
| FR-CRM-002 | Actividades y tareas | Crear tareas con responsable, fecha compromiso y estado; reasignar; ver pendientes propias y del equipo | ACT-05, ACT-10, ACT-03 | BR-CRM-002 | E1 | 001 | G-CRM-03 | PROPUESTO | UC-CRM-01 |
| FR-CRM-003 | Recordatorios | Avisar al responsable cuando una actividad vence o está por vencer | ACT-16 | — | E1 en pantalla; V1 por bandeja | 002, FR-CORE-022 | G-CRM-04 | PROPUESTO | UC-CRM-01 |
| FR-CRM-004 | Historial de relación | Ver en la ficha del tercero, en orden cronológico, sus interacciones y sus operaciones | ACT-05, ACT-10 | BR-CRM-004 | E1 | FR-TER-009 | CAP-081, CAP-083 | CONFIRMADO | UC-TER-04 |
| FR-CRM-005 | Seguimiento de cotizaciones | Listar cotizaciones abiertas y por vencer del vendedor; registrar seguimiento y resultado | ACT-05 | BR-CRM-003 | E1 | FR-VEN-003 | G-CRM-07 | PROPUESTO | UC-CRM-02 |
| FR-CRM-006 | Seguimiento de presupuestos de taller | Listar presupuestos no autorizados y trabajos recomendados no realizados; generar actividad de seguimiento | ACT-10 | — | E2 | FR-TAL-016, FR-TAL-020 | G-CRM-09 | PROPUESTO | UC-CRM-02 |
| FR-CRM-007 | Recordatorio de servicio | Generar actividad o aviso cuando una unidad se acerca a su próximo servicio por fecha o uso | ACT-16, ACT-10 | — | V1 | FR-TAL-049 | CAP-132 | CONFIRMADO | — |
| FR-CRM-008 | Prospectos | Registrar prospectos con origen e interés | ACT-05 | BR-CRM-001 | V1 | FR-TER-001 | G-CRM-01 | PROPUESTO | UC-CRM-03 |
| FR-CRM-009 | Conversión de prospecto | Convertir un prospecto en cliente sin crear otra ficha | ACT-05 | BR-CRM-001 | V1 | 008 | G-CRM-01 | PROPUESTO | UC-CRM-03 |
| FR-CRM-010 | Oportunidades | Registrar oportunidades con monto estimado, etapa, probabilidad y fecha esperada; ganar o perder con motivo | ACT-05, ACT-03 | BR-CRM-003 | V1 | 008 | G-CRM-06 | PROPUESTO | UC-CRM-03 |
| FR-CRM-011 | Embudos | Definir etapas del embudo por empresa y ver las oportunidades por etapa | ACT-02, ACT-03 | — | V1 | 010 | G-CRM-06 | PROPUESTO | UC-CRM-03 |
| FR-CRM-012 | Segmentación | Agrupar terceros por criterios (clasificación, zona, compras, unidades) y guardar el segmento | ACT-03, ACT-09 | — | V1 | FR-TER-002 | G-CRM-05 | PROPUESTO | — |
| FR-CRM-013 | Comunicaciones | Guardar el historial de mensajes enviados y recibidos por canales externos | ACT-16 | — | V2 | Integración de mensajería | G-CRM-10 | PROPUESTO | — |
| FR-CRM-014 | Indicadores | Actividades vencidas, tasa de conversión de cotizaciones, oportunidades por etapa, clientes sin compra en un periodo | ACT-03, ACT-13 | BR-REP-001 | E1 dos primeros; V1 resto | 002, 005 | G-CRM-13 | PROPUESTO | — |

## 11. REP — Reportes y analítica

Objetivo: información para decidir, sin modificar datos. Las fórmulas se fijan en la especificación de cada reporte.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-REP-001 | Ventas | Ventas por día, periodo, caja, vendedor, producto, marca y categoría; descuentos; devoluciones; más vendidos | ACT-03, ACT-13 | BR-REP-001 | E1 | VEN | CAP-150 | CONFIRMADO | UC-REP-01 |
| FR-REP-002 | Inventario | Existencias y valuación, por agotarse, sin rotación, negativos, kardex resumido | ACT-03, ACT-07 | BR-REP-001 | E1 | INV | CAP-150, CAP-060 | CONFIRMADO | UC-REP-01 |
| FR-REP-003 | Caja | Cortes, diferencias de caja, cobros por forma de pago | ACT-03, ACT-09 | BR-REP-001 | E1 | POS | CAP-150 | CONFIRMADO | UC-REP-01 |
| FR-REP-004 | Compras y cartera | Compras por proveedor, pendientes de recibir, cartera por cliente | ACT-08, ACT-09 | BR-REP-001 | E1 cartera; V1 resto | COM, FIN | CAP-150 | CONFIRMADO | — |
| FR-REP-005 | Márgenes | Margen por producto, marca y línea; ventas bajo margen autorizadas | ACT-03, ACT-13 | BR-REP-001 | E1 | VEN, INV | CAP-151 | CONFIRMADO | — |
| FR-REP-006 | Exportación | Exportar cualquier reporte a hoja de cálculo y PDF | Todos con permiso | — | E1 | — | CAP-151 | CONFIRMADO | — |
| FR-REP-007 | Indicadores de taller | Indicadores de FR-TAL-050 | ACT-11, ACT-03 | BR-REP-001 | E2 básicos; V1 resto | TAL | CAP-127 | CONFIRMADO; fórmulas PROPUESTAS | — |
| FR-REP-008 | Indicadores CRM | Indicadores de FR-CRM-014 | ACT-03 | BR-REP-001 | V1 | CRM | G-CRM-13 | PROPUESTO | — |
| FR-REP-009 | Consolidado | Reportes consolidados y comparativos entre sucursales, con antigüedad del dato | ACT-13 | BR-REP-001 | V1 | FR-SYN-008 | CAP-148 | CONFIRMADO | — |
| FR-REP-010 | Analítica avanzada | Rotación, obsolescencia, pronóstico, rentabilidad por sucursal, anomalías | ACT-13 | — | FUT | 009 | CAP-152 | CONFIRMADO | — |
| FR-REP-011 | Tablero ejecutivo | Tablero con los indicadores principales de la empresa | ACT-13 | BR-REP-001 | V1 | 001–005 | D-15 §3.2 J | PROPUESTO | — |
| FR-REP-012 | Rendimiento de vendedores | Ventas, descuentos y devoluciones por vendedor | ACT-03 | BR-REP-001 | E1 | VEN | CAP-150 | CONFIRMADO | — |
