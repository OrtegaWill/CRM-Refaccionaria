# Cotejo de `permisos.md` contra el código (IT-983, 2026-12-26)

Base: `origin/main` c4ce67724. Documento: `refaccionarias-platform/docs/02-requirements/permisos.md` (117 permisos con código en las matrices §3). Código: los 14 `Declaracion*.cs` de `src/backend/Modulos/*/*.Contratos/` (121 permisos con `RolesSemilla`) y las rutas con `ConPermiso`. Método: lectura y `git grep`; un script de solo lectura comparó código de permiso y roles semilla (columnas AE..DI) contra las filas de la matriz. No se corrigió nada ni se corrieron pruebas.
Control (DEC-110): quitado `core.modulo.habilitar` de una copia temporal del documento, el cotejo lo lista como «código sin documento» (`DeclaracionCore.cs:49`). Pasa.
Rutas verificadas por muestra: `POST/DELETE /ter/terceros/{id}/roles` (D1 de IT-982) y `POST/DELETE /pos/ventas-espera` (D2, D3): coinciden con lo que describe IT-982; la matriz no contradice el código.

## 1. Documento sin código (2)
| Permiso | `permisos.md` | Hallazgo | Sev. | Ficha propuesta |
|---|---|---|---|---|
| `rep.consolidado.consultar` | L207 (AE, DI) | No se declara: `DeclaracionReportes.cs:7` lo dice. No hay ruta que lo exija. | Baja | Decisión: quitar la fila o marcarla «V2». |
| `ter.tercero.fusionar` | L67 (AE, AD) | Ni declaración ni ruta (`git grep fusionar` sin resultados en TER). | Baja | Decisión de Ortega: ficha de código si se quiere, o marcar «pendiente» en el documento. |

## 2. Código sin documento en las matrices (14)
Ninguno concede de más que lo que su texto de ficha ya trae; faltan filas en la matriz.
| Permiso | Código | Roles semilla del código | Sev. | Ficha propuesta |
|---|---|---|---|---|
| `ter.tercero.inactivar`, `ter.tercero.bloquear` | `DeclaracionTerceros.cs:66-67` | solo AE | Media | Ficha de documentación: agregar filas §3.1 (el catálogo ya los cita). |
| `core.respaldo.consultar` | `DeclaracionCore.cs:50` | solo AE | Baja | Ídem §3.1. |
| `cat.precio.autorizar` | `DeclaracionCatalogo.cs:68` | solo AE | Media | Ídem §3.2 (solo está en el texto). |
| `com.requisicion.registrar`, `com.documento_proveedor.registrar`, `com.documento_proveedor.autorizar_diferencia` | `DeclaracionCompras.cs:87-89` | solo AE | Media | Ídem §3.3. |
| `fin.saldo_inicial.cargar`, `fin.saldo_inicial.autorizar_reversa`, `fin.cxp.autorizar_reversa`, `fin.cxp.consultar` | `DeclaracionFinanzas.cs:77-78,80-81` | solo AE | Media (dinero, pero solo AE) | Ídem §3.3. |
| `tal.mano_obra.precio_bajo_minimo.autorizar`, `tal.entrega.sin_pago.autorizar`, `tal.orden.cancelacion.autorizar` | — | — | — | Falsos positivos de mi script (cuatro segmentos): están en el documento L178, L182, L185 y coinciden (AE, GS, JT=0). |

## 3. Rol por defecto distinto
### 3.1 El código concede de más (sobre la matriz)
**H-1 (ALTA, dinero, caja, inventario; una sola decisión de negocio).** El Administrador de empresa viene en `RolesSemilla` de permisos que la matriz le deja vacíos. Contradice §4 regla 7 del documento («el administrador configura, no opera caja ni taller»). El código lo justifica (`DeclaracionCatalogo.cs:72`, «el rol semilla conserva todos los permisos», AC-IT053-5) pero no hay decisión que lo apruebe para operación. Afectados, todos AE «solo código»:
- Caja: `pos.turno.abrir` `DeclaracionCaja.cs:60`, `pos.cobro.registrar` :61, `pos.movimiento.registrar` :62, `pos.movimiento.autorizar_retiro` :63, `pos.corte.realizar` :64.
- Ventas: `ven.cotizacion.crear` `DeclaracionVentas.cs:87`, `ven.venta.crear` :89, `ven.descuento.manual` :90, `ven.precio.modificar` :92, `ven.venta.cancelar` :95, `ven.devolucion.registrar` :97, `ven.anticipo.recibir` :100.
- Inventario: `inv.movimiento.registrar` `DeclaracionInventarios.cs:97`, `inv.reserva.liberar` :98, `inv.conteo.ejecutar` :100, `inv.ajuste.solicitar` :101, `inv.traspaso.solicitar` :103, `inv.traspaso.autorizar` :104, `inv.traspaso.recibir` :105. Ojo: `inv.conteo.ejecutar` y `inv.ajuste.autorizar` en el mismo rol rompen §4 regla 5 si una persona los reúne (la separación de autorizador la cubre BR-CORE-011 en tiempo de ejecución; no se probó aquí).
- Compras y finanzas: `com.compra.registrar` `DeclaracionCompras.cs:83`, `com.recepcion.registrar` :84, `com.devolucion.registrar` :86, `fin.abono.registrar` `DeclaracionFinanzas.cs:75`.
- Fiscal: `fis.factura.emitir` `DeclaracionFiscal.cs:99`, `fis.global.emitir` :101, `fis.comprobante.consultar` :104.
- Taller (AE operativo): `tal.cita.administrar`, `tal.orden.abrir`, `tal.diagnostico.registrar`, `tal.presupuesto.elaborar`, `tal.presupuesto.registrar_autorizacion`, `tal.asignacion.administrar`, `tal.refaccion.solicitar|entregar|devolver`, `tal.actividad.registrar`, `tal.calidad.liberar`, `tal.orden.cerrar|entregar|cancelar`, `tal.garantia.registrar` (`DeclaracionTaller.cs:101-120`).
- Otros: `crm.actividad.registrar` `DeclaracionCrm.cs:80`, `crm.oportunidad.administrar` :82, `rep.ventas.consultar_propias` `DeclaracionReportes.cs:66`, `rep.caja.consultar_propios` :70, `cat.precio_sucursal.administrar` `DeclaracionCatalogo.cs:73`.
Efecto: el AE puede cobrar, cortar caja y mover inventario sin gerente. No es fuga entre empresas ni sucursales. Mitigación existente: autorizaciones (BR-CORE-004). Ficha propuesta: decisión de Ortega (conservar y corregir el documento, o quitar a AE de los permisos operativos con ficha de código y migración de las copias de rol).
**H-2 (Media).** `syn.emergencia.activar` y `syn.emergencia.operar` traen además AE (`DeclaracionSincronizacion.cs`, bloques de EmergenciaActivar y EmergenciaOperar); la matriz solo da GS y CA. Misma decisión que H-1. DV2-06 exige credencial propia, lo que reduce el riesgo.

### 3.2 La matriz concede y el código no (por defecto más restrictivo)
| Permiso | Documento | Código | Sev. | Ficha propuesta |
|---|---|---|---|---|
| `core.parametro.editar` GS=L | L49 | solo AE, `DeclaracionCore.cs:47` | Media | Decisión: dar a GS con límite (ficha de semilla) o corregir la matriz. |
| `core.bitacora.consultar` GS=C, DI=C | L52 | solo AE, `DeclaracionCore.cs:46` | Media | Ídem. |
| `cat.precio.administrar` GS=L | L88 | solo AE, `DeclaracionCatalogo.cs:66` | Media | Ídem (ya hay texto de DEC-209 sobre el margen). |
| `syn.dispositivo.administrar` GS=S | L53 | solo AE, `DeclaracionSincronizacion.cs:48`; las rutas (`RutasDeDispositivos.cs:23`) usan el mismo permiso | Media | El texto de §3.1 dice que el Gerente suspende y consulta (DEC-283, O1) y el código no se lo da: decisión + ficha. |
Todos son menos acceso del documentado: no hay riesgo de fuga, sí de que una operación documentada no funcione para ese rol.

## 4. Permisos y roles que coinciden
Los restantes permisos declarados coinciden en roles con la matriz (incluidos los nuevos desde el 7-dic: taller, FIN-002, portal, emergencia, equipos, `rep.exportaciones.administrar`, `crm.etapa.administrar`). Límites (`AdmiteLimite`, `=0`) coinciden donde el documento marca «L» (`com.compra.autorizar` GS=0, `ven.*`, `inv.ajuste.autorizar` SU=0, `tal.orden.cancelar` AS=0).

## 5. Conteo y límites del cotejo
- Discrepancias: 2 + 14 (de las que 3 son falsos positivos descartados) + H-1 y H-2 + 4. **Todas tienen ficha propuesta o decisión pedida (arriba): 0 sin destino.**
- No verificado: que cada ruta use el permiso que dice la matriz para cada operación (solo muestra: D1, D2, D3 y las de TER roles); el verificador de arranque (DEC-155) y las pruebas de contrato lo cubren, no se corrieron.
- No hay faltantes ni excesos en rutas de seguridad (`core.usuario.administrar`, `core.rol.administrar`, `core.folio.administrar`): coinciden, solo AE.
