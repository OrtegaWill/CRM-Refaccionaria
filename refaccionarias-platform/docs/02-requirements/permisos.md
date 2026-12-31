# Modelo de permisos (RBAC)

Fase 2 — 2026-11-29 — Estado: PROPUESTO

## 1. Modelo

- **Permiso**: una operación sobre un recurso de un módulo, con código `modulo.recurso.operacion` (ejemplo: `ven.venta.cancelar`).
- **Rol**: conjunto de permisos con nombre. Los roles son configurables por empresa; la plataforma entrega una semilla.
- **Asignación**: usuario + rol + **alcance**. El alcance es una organización, una empresa o una sucursal. Un usuario puede tener asignaciones distintas en sucursales distintas.
- **Límite**: algunos permisos llevan un valor (porcentaje máximo de descuento, monto máximo de autorización de compra). El límite se define en el rol.
- **Permiso de autorizar**: los permisos `*.autorizar` permiten aprobar la excepción que otro usuario solicitó (FR-CORE-009).
- **Módulo desactivado**: sus permisos de escritura dejan de autorizar escrituras; los de consulta se conservan (BR-CORE-008). Las rutas de lectura histórica aprobadas (DEC-212) siguen pidiendo el permiso que declaran, aunque ese permiso también sirva para escribir.
- **Terminal**: además del permiso del usuario, el tipo de terminal debe admitir el módulo (BR-SYN-003).

Evaluación de una petición: módulo activo en la empresa y sucursal → terminal autorizada para el módulo → el usuario tiene el permiso en el alcance de la sucursal del token → se respeta el límite, o existe una autorización registrada.

Fuentes: D-01 §6.3, D-02 §3.10 y §13, D-05 §8, D-15 §2.4. La granularidad por operación está CONFIRMADA; que los roles sean configurables con semilla unificada está CONFIRMADO (DEC-053); el contenido de la semilla es PROPUESTO.

## 2. Roles semilla

| Rol semilla | Actor | Alcance por defecto |
|---|---|---|
| Administrador de empresa | ACT-02 | Empresa |
| Gerente de sucursal | ACT-03 | Sucursal |
| Supervisor | ACT-04 | Sucursal |
| Vendedor | ACT-05 | Sucursal |
| Cajero | ACT-06 | Sucursal |
| Almacenista | ACT-07 | Sucursal |
| Comprador | ACT-08 | Empresa |
| Administrativo | ACT-09 | Empresa |
| Asesor de servicio | ACT-10 | Sucursal |
| Jefe de taller | ACT-11 | Sucursal |
| Mecánico | ACT-12 | Sucursal, limitado a sus órdenes |
| Dirección (consulta) | ACT-13 | Empresa |

## 3. Matriz de permisos por operación

Claves: **S** = permitido; **L** = permitido con límite; **A** = puede autorizar la excepción de otro; **C** = solo consulta; **P** = solo lo propio (sus documentos, su turno, sus órdenes); vacío = sin acceso.

Columnas: AE administrador de empresa, GS gerente, SU supervisor, VE vendedor, CA cajero, AL almacenista, CO comprador, AD administrativo, AS asesor de servicio, JT jefe de taller, ME mecánico, DI dirección.

### 3.1 Núcleo y terceros

| Permiso | AE | GS | SU | VE | CA | AL | CO | AD | AS | JT | ME | DI |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `core.sucursal.administrar` | S | | | | | | | | | | | |
| `core.usuario.administrar` | S | | | | | | | | | | | |
| `core.rol.administrar` | S | | | | | | | | | | | |
| `core.parametro.editar` | S | L | | | | | | | | | | |
| `core.folio.administrar` | S | | | | | | | | | | | |
| `core.modulo.habilitar` | (ACT-01) | | | | | | | | | | | |
| `core.bitacora.consultar` | S | C | | | | | | | | | | C |
| `syn.dispositivo.administrar` | S | S | | | | | | | | | | |
| `syn.enlace.administrar` | S | | | | | | | | | | | |
| `syn.revision.resolver` | S | | | | | | | | | | | |
| `syn.version.publicar` | S | | | | | | | | | | | |
| `syn.estado.consultar` | S | | | | | | | | | | | |
| `syn.version.confirmar` (local de la sucursal; DEC-284, DEC-286) | S | S | | | | | | | | | | |
| `syn.salto_folios.solicitar` (local de la sucursal; DEC-346, DEC-348) | S | S | S | | | | | | | | | |
| `syn.salto_folios.firmar` (local de la sucursal; DEC-346, DEC-348) | S | S | | | | | | | | | | |
| `syn.emergencia.activar` (alcance de su sucursal; V2) | | S | | | | | | | | | | |
| `syn.emergencia.operar` (alcance sucursal; V2) | | | | | S | | | | | | | |
| `ter.tercero.consultar` | S | S | S | S | S | | S | S | S | S | | C |
| `ter.tercero.crear` | S | S | S | S | | | S | S | S | | | |
| `ter.tercero.editar` | S | S | S | | | | | S | | | | |
| `ter.tercero.editar_contacto` | S | S | S | S | | | S | S | S | | | |
| `ter.tercero.condiciones` (precio, descuento) | S | S | | | | | | S | | | | |
| `ter.tercero.importar` (solo alcance de empresa; DEC-207) | S | | | | | | | | | | | |
| `ter.tercero.fusionar` | S | | | | | | | S | | | | |
| `ter.unidad.administrar` | S | S | S | S | | | | | S | S | | |

El «L» de editar tercero (vendedor, comprador, asesor) es el permiso limitado `ter.tercero.editar_contacto` (DEC-219 H-29 A; SPEC-TER-001 §5.2, provisional): solo contactos y direcciones, sin condiciones, crédito, roles, estado ni datos fiscales. Quien tiene `ter.tercero.editar` también los escribe. El código lo siembra solo en los roles semilla (asesor de servicio lo recibe cuando TAL declare su rol); las copias de rol hechas antes **no lo reciben solas**: un administrador debe agregarlo.

Roles de un tercero (DEC-219 H-28 A; SPEC-TER-001 §5.1): agregar el rol «cliente» pide `ter.tercero.crear`; agregar cualquier otro rol y quitar roles piden `ter.tercero.editar`.

Sincronización con el central (SPEC-SYN-002 §10; SC-034, D-01): `syn.enlace.administrar`, `syn.revision.resolver`, `syn.version.publicar` y `syn.estado.consultar` los trae solo el Administrador de empresa, con alcance de empresa, igual que `syn.dispositivo.administrar`. Los roles del portal se agregan con SPEC-SYN-003.

Confirmación de versiones en la sucursal (DEC-284; SPEC-SYN-002 §8.5 y SPEC-SYN-003 §8.8): `syn.version.confirmar` (alcance sucursal) permite confirmar o rechazar una versión que quedó `en_espera` por cambiar más precios que el umbral de esa sucursal. Lo traen el Administrador de empresa y el Gerente de sucursal (DEC-286; la fila de la tabla lo marca y la prueba de arquitectura AC_IT053_4 lo exige). Portal (DEC-282, DEC-284): editan la política de precios quienes tienen `cat.precio.administrar` con alcance de empresa y publican quienes tienen `syn.version.publicar`; hoy los dos son solo del Administrador de empresa. Un precio bajo el costo lo autoriza quien tiene `cat.precio.autorizar` con alcance de empresa, con motivo y segundo factor (puede ser la misma persona). Administrar PCs desde el portal usa `syn.dispositivo.administrar` (DEC-280, DEC-281), pero dar de alta, reactivar y reasignar es solo del rol de Administrador de empresa; el Gerente de sucursal sigue solo con suspender y consultar (DEC-283, O1).

Firma del salto de folios de una restauración (DEC-346, DEC-348; SPEC-SYN-002 §8.9): `syn.salto_folios.solicitar` (Administrador de empresa, Gerente de sucursal y Supervisor) permite ver los saltos propuestos y pedir la firma; `syn.salto_folios.firmar` (Administrador de empresa y Gerente de sucursal) la da. Ambos son locales, sin límite y sin alcance de empresa. Quien solicita no firma, aunque la empresa permita la autoautorización.

Modo emergencia, V2 (SC-036; DEC-243, ADR-015 punto 2 y 6, SPEC-SYN-005 §9): `syn.emergencia.activar` (abrir y pedir el cierre desde el portal, con segundo factor) lo trae el Gerente de sucursal con alcance de su sucursal (DV2-09 = A); `syn.emergencia.operar` lo trae el Cajero, con alcance sucursal, y solo opera quien además tiene dada de alta su credencial de emergencia propia (DV2-06 = B). Qué otros roles los llevan, incluido quien autoriza una excepción en emergencia (ADR-015 punto 4), no lo fijan ADR ni SPEC: pendiente de dato.

Importación (SPEC-TER-001 §14.3; código de IT-200): `ter.tercero.importar` exige alcance de empresa y el código lo siembra solo en «Administrador de empresa». Para enviar un archivo se exigen además `ter.tercero.crear` y `ter.tercero.editar` y, si alguna columna de condiciones trae valor, `ter.tercero.condiciones`.

### 3.2 Catálogo e inventarios

| Permiso | AE | GS | SU | VE | CA | AL | CO | AD | AS | JT | ME | DI |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `cat.producto.administrar` | S | | | | | | S | | | | | |
| `cat.producto.alta_urgente` | S | S | S | S | S | S | S | S | S | S | S | |
| `cat.precio.administrar` | S | L | | | | | | | | | | |
| `cat.precio.consultar` | S | S | S | S | S | | | | | | | |
| `cat.precio_sucursal.administrar` (alcance sucursal; V2) | | S | | | | | | | | | | |
| `ven.cotizacion.consultar_todas` | S | S | S | | | | | | | | | |
| `cat.producto.consultar` | S | S | S | S | S | S | S | S | S | S | S | C |
| `cat.costo.consultar` | S | S | | | | | S | S | | | | C |
| `aut.catalogo.importar` | S | | | | | | | | | | | |
| `aut.compatibilidad.revisar` | S | | | | | | S | | | | | |
| `inv.existencia.consultar` | S | S | S | S | S | S | S | S | S | S | S | C |
| `inv.existencia.consultar_red_cantidad` (cantidad exacta de otras sucursales; SPEC-INV-003) | S | S | | | | S | | | | | | |
| `inv.movimiento.registrar` (entradas y salidas manuales) | | S | | | | S | | | | | | |
| `inv.ajuste.solicitar` | | S | S | | | S | | | | | | |
| `inv.ajuste.autorizar` | A | A | L | | | | | | | | | |
| `inv.conteo.ejecutar` | | S | S | | | S | | | | | | |
| `inv.traspaso.solicitar` | | S | S | S | | S | | | | | | |
| `inv.traspaso.autorizar` | | A | A | | | | | | | | | |
| `inv.traspaso.recibir` | | S | | | | S | | | | | | |
| `inv.negativo.autorizar` | A | A | | | | | | | | | | |
| `inv.reserva.liberar` | | S | S | | | S | | | | | | |
| `inv.saldo.recalcular` | S | | | | | | | | | | | |

`inv.existencia.consultar_red_cantidad` (SC-035, DEC-243 punto 2): alcance de empresa. Quien lo tiene ve el `disponible` exacto de otras sucursales; los demás, con `inv.existencia.consultar`, solo `hayExistencia`.

`cat.precio.administrar` y el margen mínimo (DEC-209, H2; DEC-211): cambiar el margen mínimo exige además `cat.precio.administrar` con alcance de empresa y solo lo cambia el Administrador de empresa. La «L» del Gerente de sucursal no incluye cambiarlo. La exige el servidor (IT-215).

Precios de sucursal, V2 (SC-036; DEC-243, SPEC-CAT-002 §5 y §9): `cat.precio_sucursal.administrar` (poner o cancelar el precio de su sucursal dentro de la política y ver los que quedaron fuera de ella) lo trae el Gerente de sucursal con alcance de su sucursal. Fijar la política de variación por lista sigue siendo `cat.precio.administrar` con alcance de empresa. Si el Administrador de empresa también lo lleva, no lo dice la SPEC: pendiente de dato.

### 3.3 Compras, ventas, caja y finanzas

| Permiso | AE | GS | SU | VE | CA | AL | CO | AD | AS | JT | ME | DI |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `com.compra.registrar` | | S | | | | | S | | | | | |
| `com.compra.autorizar` | A | L | | | | | | | | | | |
| `com.recepcion.registrar` | | S | | | | S | S | | | | | |
| `com.recepcion.autorizar` | S | S | | | | | | | | | | |
| `com.devolucion.registrar` | | S | | | | | S | | | | | |
| `ven.cotizacion.crear` | | S | S | S | | | | | S | | | |
| `ven.venta.crear` | | S | S | S | S | | | | | | | |
| `ven.descuento.manual` | | L | L | L | L | | | | L | | | |
| `ven.descuento.autorizar` | A | A | L | | | | | | | | | |
| `ven.precio.modificar` | | L | L | | | | | | | | | |
| `ven.precio.autorizar` | A | A | L | | | | | | | | | |
| `ven.margen.autorizar` (vender bajo el margen mínimo, sin límite; DEC-148) | A | A | | | | | | | | | | |
| `ven.venta.cancelar` (solicitar) | | S | S | S | S | | | | | | | |
| `ven.cancelacion.autorizar` | A | A | A | | | | | | | | | |
| `ven.devolucion.registrar` | | S | S | | S | | | | | | | |
| `ven.devolucion.autorizar` | A | A | A | | | | | | | | | |
| `ven.devolucion.autorizar_fuera_de_plazo` | S | | | | | | | | | | | |
| `ven.anticipo.recibir` | | S | S | | S | | | | | | | |
| `ven.anticipo.autorizar` | S | A | A | | | | | | | | | |
| `pos.turno.abrir` | | S | S | | S | | | | | | | |
| `pos.cobro.registrar` | | S | S | | P | | | | | | | |
| `pos.movimiento.registrar` (entradas; retiros y salidas, además, el siguiente) | | S | S | | P | | | | | | | |
| `pos.movimiento.autorizar_retiro` (retiros y salidas de caja; provisional, DEC-234) | | A | A | | | | | | | | | |
| `pos.corte.realizar` | | S | S | | P | | | | | | | |
| `pos.corte.autorizar_diferencia` | A | A | A | | | | | | | | | |
| `pos.turno.reabrir` | A | A | | | | | | | | | | |
| `fin.credito.administrar` | S | | | | | | | S | | | | |
| `fin.credito.autorizar_excedente` | A | A | | | | | | L | | | | |
| `fin.abono.registrar` | | S | S | | S | | | S | | | | |
| `fin.abono.autorizar_reversa` | S | | | | | | | | | | | |
| `fin.abono.autorizar_descuento` (descuento por liquidación del adeudo total; siempre se pide, sin tope; DEC-339) | S | S | | | | | | | | | | |
| `fin.cxp.administrar` | S | | | | | | | S | | | | |
| `fis.factura.emitir` | | S | S | S | S | | | S | S | | | |
| `fis.factura.cancelar` | A | L | | | | | | S | | | | |
| `fis.global.emitir` | | | | | | | | S | | | | |
| `fis.global.elegir_forma_pago` (elegir la forma de pago de la global cuando hay empate; DEC-354) | | | | | | | | S | | | | |
| `fis.emisor.administrar` | S | | | | | | | | | | | |
| `fis.clave.administrar` | S | | | | | | | S | | | | |
| `fis.comprobante.consultar` | | S | S | S | S | | | S | S | | | |

### 3.4 CRM y taller

| Permiso | AE | GS | SU | VE | CA | AL | CO | AD | AS | JT | ME | DI |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `crm.actividad.registrar` | | S | S | P | | | | P | P | P | | |
| `crm.actividad.consultar_todas` | S | S | S | | | | | | | S | | C |
| `crm.oportunidad.administrar` | | S | S | P | | | | | P | | | |
| `crm.etapa.administrar` (etapas del embudo; SPEC-CRM-002) | S | | | | | | | | | | | |
| `tal.cita.administrar` | | S | | | | | | | S | S | | |
| `tal.orden.abrir` | | S | | | | | | | S | S | | |
| `tal.orden.consultar` | S | S | S | C | C | C | | C | S | S | P | C |
| `tal.orden.consultar_todas` | S | S | S | C | C | C | | C | S | S | | C |
| `tal.importe.consultar` | S | S | S | C | C | | | C | S | S | | C |
| `tal.diagnostico.registrar` | | | | | | | | | | S | P | |
| `tal.presupuesto.elaborar` | | S | | | | | | | S | S | | |
| `tal.presupuesto.registrar_autorizacion` | | S | | | | | | | S | S | | |
| `tal.asignacion.administrar` | | S | | | | | | | | S | | |
| `tal.refaccion.solicitar` | | | | | | | | | S | S | P | |
| `tal.refaccion.entregar` | | S | | | | S | | | | | | |
| `tal.refaccion.devolver` | | | | | | S | | | | S | | |
| `tal.actividad.registrar` | | | | | | | | | | S | P | |
| `tal.mano_obra.precio_bajo_minimo.autorizar` | A | A | | | | | | | | L | | |
| `tal.calidad.liberar` | | S | | | | | | | | S | | |
| `tal.orden.cerrar` | | S | | | | | | | S | S | | |
| `tal.orden.entregar` | | S | | | | | | | S | S | | |
| `tal.entrega.sin_pago.autorizar` | A | A | | | | | | | | | | |
| `tal.orden.cancelar` | | | | | | | | | L | S | | |
| `tal.garantia.registrar` | | S | | | | | | | S | S | | |
| `tal.orden.cancelacion.autorizar` | A | A | | | | | | | | A | | |
| `tal.consumo_no_cobrado.autorizar` | A | A | | | | | | | | | | |

CRM (SC-035): `crm.etapa.administrar` solo para el Administrador de empresa, con alcance de empresa (T-07 de V1-c; antes la SPEC decía «sin permiso nuevo»). En `crm.oportunidad.administrar`, la «P» del Asesor de servicio es lo que tiene a cargo, como el vendedor, hasta que exista el origen taller (CR6); entonces se agrega lo que nace del taller (DEC-243 punto 6).

Taller (SC-024, planeado): sin `tal.orden.consultar_todas` solo existen las órdenes con asignación vigente; sin `tal.importe.consultar` no viaja ningún precio, descuento, impuesto ni total. El asesor tiene `tal.orden.cancelar` con límite 0: siempre pide autorización. Los roles Asesor de servicio, Jefe de taller y Mecánico se crean con E2 (DEC-159).

`tal.refaccion.devolver` (SC-025, DEC-209 D12): la devolución la registran el almacenista y el jefe de taller; el mecánico no.

### 3.5 Reportes

| Permiso | AE | GS | SU | VE | CA | AL | CO | AD | AS | JT | ME | DI |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `rep.ventas.consultar` | S | S | S | | | | | S | | | | S |
| `rep.ventas.consultar_propias` (solo las del usuario; SPEC-REP-001 §6.1) | | | | S | | | | | | | | |
| `rep.inventario.consultar` | S | S | S | | | S | S | | | | | S |
| `rep.compras.consultar` | S | S | S | | | S | S | | | | | S |
| `rep.pagar.consultar` | S | S | S | | | | | S | | | | S |
| `rep.margen.consultar` | S | S | | | | | | | | | | S |
| `rep.caja.consultar` | S | S | S | | | | | S | | | | S |
| `rep.caja.consultar_propios` (solo los turnos del usuario; SPEC-REP-001 §6.1) | | | | | S | | | | | | | |
| `rep.taller.consultar` | S | S | | | | | | | S | S | | S |
| `rep.consolidado.consultar` | S | | | | | | | | | | | S |
| `rep.crm.consultar` (indicadores de CRM; SPEC-REP-002 §5.4) | S | S | S | | | | | | | S | | C |
| `rep.exportaciones.administrar` (ver las exportaciones de toda la empresa en Administración > Exportaciones, sin descargar; IT-892) | S | | | | | | | | | | | |

`rep.taller.consultar` no se da al Mecánico (IT-581, menor privilegio): el panel del taller muestra las cifras de toda la sucursal y el permiso «solo lo propio» (su anterior `P`) no existe todavía; puede ampliarse cuando exista. El Asesor de servicio sí lo tiene (decisión de Ortega, 2026-12-13); los importes exigen además `tal.importe.consultar`.

`rep.crm.consultar` (SC-035, DEC-243 punto 3): los mismos roles que `crm.actividad.consultar_todas` (§3.4).

`rep.exportaciones.administrar` (IT-892, decisión de Ortega del 2026-12-25): solo el Administrador de empresa; el Gerente de sucursal queda fuera por ahora. Da la lista de las exportaciones de toda la empresa, solo en las sucursales donde se tiene, sin filtros guardados ni descarga; cada consulta queda en la bitácora.

## 4. Reglas que la matriz debe cumplir

1. Quien solicita una excepción no la autoriza (BR-CORE-011).
2. Ver costos y márgenes es un permiso aparte de ver precios.
3. El mecánico solo ve las órdenes donde está asignado y no ve precios de venta ni datos de crédito del cliente.
4. El cajero no modifica precios ni cancela sin autorización.
5. Quien ejecuta un conteo no autoriza sus diferencias.
6. Quien libera calidad no es el técnico que ejecutó, salvo parámetro en contrario (BR-TAL-018).
7. Ningún rol semilla da acceso a todos los módulos; el administrador de empresa configura, no opera caja ni taller.

## 5. Pendiente

Los límites concretos (porcentaje de descuento por rol, monto de autorización de compras, tolerancia de diferencias de caja) son datos de configuración que debe dar el negocio (DP-26).

Nota (DEC-099): se retiró el rol semilla «Administrador de plataforma», cuyo alcance de organización contradice DEC-080. Los demás roles semilla se crean cuando existan sus módulos.

Nota (SC-016, DEC-132; SC-014, DEC-115): se agregan `cat.precio.consultar`, `ven.devolucion.autorizar_fuera_de_plazo`, `ven.anticipo.autorizar`, `fin.abono.autorizar_reversa` y `com.recepcion.autorizar`, con «S» solo para el Administrador de empresa. Qué otros roles los llevan, y con qué límite, lo decide Ortega.

Nota (DEC-204, D-04): `ven.anticipo.autorizar` lo traen además los roles de origen Gerente de sucursal y Supervisor. Quien solicita la devolución no la autoriza (regla 1 de §4). La concesión llega a los roles de origen al arrancar; las copias que ya tenga una empresa no cambian solas.
