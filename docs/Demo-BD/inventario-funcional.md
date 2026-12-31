# Inventario funcional real para la demo (D0, IT-442)

Auditoría de solo lectura de `origin/main` en `a4feac35` (2026-12-08). Fuente: código y migraciones, no solo los `LEEME.md`
(se leyeron y coinciden en lo verificado). Rutas abreviadas: `B/` = `refaccionarias-platform/src/backend/`, `M/` =
`refaccionarias-platform/database/migrations/`, `F/` = `refaccionarias-platform/src/frontend/aplicacion/src/app/`.
Lo que no se comprobó en el código dice **no verificado** o **pendiente de dato**. Nada de aquí se inventa para la demo.

## 1. Resumen por módulo

| Módulo | Estado | Pantallas (bandera de producción, `F/entorno.ts`) | Se puede poblar hoy por rutas reales |
|---|---|---|---|
| CORE | Implementado y operativo | sí (`core002`) | usuarios, roles (por copia), asignaciones, parámetros, catálogos, series, módulos. **No**: organización, primera empresa, sucursal y administrador (solo comando `primera-configuracion`) |
| SYN | Implementado (PCs); central solo simulada | sí (`pcConParDeClaves`) | alta de PC, código, activación con par de claves, suspender, revocar |
| TER | Implementado y operativo | sí (`terCat`) | clientes, proveedores, prospectos, contactos, direcciones, condiciones, clasificaciones, unidades, importación CSV |
| CAT | Implementado y operativo | sí (`terCat`) | unidades, impuestos, categorías, marcas, conceptos, listas y precios, márgenes, importación CSV |
| INV | Implementado y operativo | sí (`inv`) | almacenes, ubicaciones, apertura (existencia inicial), movimientos manuales, ajustes, conteos, traspasos, mínimos |
| COM | Implementado y operativo | sí (`com`) | compras, requisiciones, cotizaciones de proveedor, órdenes, recepciones parciales, correcciones, devoluciones a proveedor, documentos de proveedor |
| VEN | Implementado y operativo | sí (`venPos`, `cotizaciones`, `devoluciones`, `anticipos`) | ventas, cotizaciones, cancelaciones, devoluciones parciales y totales, saldo a favor, anticipos, reglas de descuento |
| POS | Implementado y operativo | sí (`venPos`) | cajas, turnos, venta con cobro, varios pagos, cobros, reembolsos, entradas, salidas, retiros, arqueo, corte, reapertura, ventas en espera |
| FIN | Implementado y operativo (CxC y CxP) | sí (`fin`) | líneas de crédito, abonos (por POS), saldos iniciales, pagos a proveedor, saldo a favor de proveedor |
| CRM | Implementado y operativo | sí (`crm`) | etapas, prospectos, oportunidades, tareas, interacciones |
| REP | Implementado y operativo (solo lectura) | sí (`rep`) | nada propio: lee lo de VEN, INV, POS y FIN; exportaciones xlsx y pdf |
| FIS | Implementado en servidor; **no operable en la demo** | **no** (`fis: false`) | ver §3.12: sin PAC elegido y el simulador no existe en compilación Release |
| AUT | Implementado y operativo | sí (`aut`) | catálogo vehicular **solo por paquete ZIP** (`POST /aut/versiones`); aplicaciones, referencias cruzadas, vínculos, números alternos, vehículo de la unidad |
| TAL | **Parcial** (recepción y asignación; OC-06 a OC-08) | **no** (`taller: false`) | técnicos, bahías, listas de verificación, órdenes abiertas, recepción y aceptación, asignaciones. Sin diagnóstico, presupuesto, refacciones, cierre ni entrega |

Habilitación de módulos en el servidor: tabla `core_modulo_habilitado` (sin fila = habilitado); dependencias en
`core_modulo` (M/core/0005-0006). Un módulo apagado responde 403 `core.modulo.deshabilitado` salvo lecturas
`.LecturaHistorica()`. Las banderas del frontend son de la compilación (`F/entorno.ts`), no de la base.

## 2. Piezas transversales (verificadas)

- **Sesión:** `POST /api/v1/core/sesiones` (sin sesión) con `nombreAcceso`, `contrasena` y `dispositivo {id, desafio, firma}`;
  responde `tokenAcceso` y `tokenRenovacion`. Peticiones con sesión: `Authorization: Bearer <tokenAcceso>` y `X-Dispositivo`.
  `POST /core/sesiones/contrasena` cambia la contraseña (obligatorio tras una temporal).
- **Idempotencia:** `B/Anfitrion.Sucursal/Idempotencia/IdempotenciaMiddleware.cs`. Cabecera `Idempotency-Key` (1-64 ASCII),
  **opcional**; solo en rutas `.Idempotente()` con sesión; vigencia 24 h por usuario y ruta (medida con `IReloj`); mismo cuerpo
  = repetición, otro cuerpo = 422 `core.idempotencia.cuerpo_distinto`. **No son idempotentes:** usuarios, roles, empresas,
  sucursales, todas las de SYN y `POST /ven/cotizaciones/{id}/convertir`. El generador debe consultar antes de crear en ellas.
- **Autorizaciones (428):** descuentos, precio, margen, cancelación, devolución, retiro, diferencia de corte, recepción de más,
  orden sobre límite, reversas. Se resuelven con `/core/autorizaciones/{id}/aprobar` por otro usuario con el permiso, o con un
  rol que ya lo tenga. `core.autorizacion.autoautorizacion_permitida` nace en `false`.
- **Bitácora y eventos:** en la misma transacción de cada operación (`IBitacora`, `ServicioDeBitacora` con `IReloj`).
- **Fechas:** ver `instalacion-reloj-y-activacion.md` §3. Todas las fechas de negocio salen de `IReloj`.
- **Semillas de migración (lo único que existe sin capturar):** monedas MXN y USD, formas de pago efectivo, tarjeta y
  transferencia (sin empresa; nombre llano desde `core/0030`), módulos, permisos `core.*` y `syn.*`, tipos de PC (caja, mostrador, almacén,
  administración, taller) con sus módulos, roles semilla (Administrador de empresa, Gerente de sucursal, Supervisor, Vendedor,
  Cajero, Almacenista, Comprador, Administrativo, Dirección; core/0016 agrega Asesor de servicio, Jefe de taller y Mecánico) y
  definiciones de parámetros. Lo que concede cada rol semilla lo registra el arranque desde las `Declaracion*.cs`. **No hay**
  productos, precios, existencias, clientes, proveedores, almacenes, cajas, motivos, etapas de CRM ni catálogo vehicular.

## 3. Detalle por módulo

### 3.1 CORE (`/api/v1/core`)
- Rutas: sesiones (arriba); `core.sucursal.administrar`: `GET /organizacion`, `GET|POST /empresas`, `GET|PUT /empresas/{id}`,
  `GET|POST /sucursales`, `PUT /sucursales/{id}`, `POST /sucursales/{id}/suspender|reactivar|baja`.
  `core.usuario.administrar`: `GET|POST /usuarios` (responde `contrasenaTemporal` y `venceEn`, 48 h, cambio obligatorio; la
  contraseña nunca se envía), `PUT /usuarios/{id}`, `POST /usuarios/{id}/bloquear|desbloquear|desactivar|reactivar|restablecer-contrasena`,
  `GET|POST /usuarios/{id}/asignaciones`, `DELETE …/asignaciones/{id}`. `core.rol.administrar`: `GET|POST /roles`, `PUT /roles/{id}`,
  `POST /roles/{id}/copiar`, `GET /permisos` (un rol semilla no se asigna: se copia, DEC-080). `core.parametro.editar`:
  `PUT /parametros/{codigo}`, `POST|PUT /catalogos/{monedas|formas-pago|motivos|divisiones-territoriales}`. `core.folio.administrar`:
  `/series`. `core.modulo.habilitar`: `/modulos/{codigo}/habilitar|deshabilitar`. También `/bitacora`, `/autorizaciones`, `/avisos`,
  `/archivos`, `/respaldos/estado`.
- Comandos del ejecutable (`B/Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs`): `migrar`, `primera-configuracion`,
  `codigo-primera-pc`, `desbloquear-usuario`, `registrar-respaldo`, `cargar-catalogos-fiscales`, `verificar-datos`, `enlazar-central`.
  `primera-configuracion` (servicio `PrimeraConfiguracion`) crea organización, empresa, sucursal, todas las series (DEC-143) y el
  administrador con copia del rol «Administrador de empresa» y contraseña temporal de 48 h; repetirlo no cambia nada.
- No por API: organización, primera empresa, sucursal y administrador; valores de parámetros a nivel organización; roles semilla.

### 3.2 SYN (`/api/v1/syn`)
- `syn.dispositivo.administrar`: `GET|POST /dispositivos`, `GET /dispositivos/{id}`, `POST /dispositivos/{id}/codigo|suspender|reactivar|revocar`.
  Sin sesión: `POST /activacion` (`codigo`, `clavePublica {kty:"EC", crv:"P-256", x, y}`, `descripcion {nombre, navegador, sistema}`),
  `POST /desafios` (`dispositivoId`), con límite de intentos (429). Estados: `pendiente → activa ↔ suspendida`, `revocada`.
- Firma: ECDSA P-256, SHA-256, formato IEEE P1363 (r‖s), base64url (`B/Modulos/Sincronizacion/Sincronizacion.Dominio/ClavePublica.cs`).
- Terminal de desarrollo de token fijo: solo en entornos `Development` y `Pruebas`; en cualquier otro el arranque falla si existe.
- Enlace con la central: solo en `Anfitrion.Central`; fuera de la demo de una sucursal.

### 3.3 TER (`/api/v1/ter`)
- Permisos `ter.tercero.{consultar,crear,editar,editar_contacto,condiciones,inactivar,bloquear,importar}`, `ter.unidad.administrar`.
  Todas las escrituras `.Idempotente()` (salvo `POST /terceros/buscar-duplicados`).
- `POST|PUT /terceros`, roles (`cliente`, `proveedor`, `prospecto`), contactos, direcciones, `GET|PUT /terceros/{id}/condiciones`,
  inactivar, reactivar, bloquear, `/clasificaciones`, `/unidades`, `/tipos-unidad`, `POST /importaciones` (CSV, con simulación).
- «Público en general» nace en la migración solo para empresas existentes; para una empresa nueva se crea perezosamente.
- Estados: tercero `activo|inactivo` (+ bloqueo); unidad `activa|baja`.

### 3.4 CAT (`/api/v1/cat`)
- Permisos `cat.producto.{consultar,administrar}`, `cat.precio.{consultar,administrar,autorizar}`, `cat.costo.consultar`. Escrituras idempotentes.
- `/conceptos` (tipos producto, servicio, concepto; desactivar, reactivar, equivalencias), `/categorias`, `/marcas`, `/unidades`,
  `/impuestos`, `/listas-precio`, `POST /precios` (`vigenteDesde` opcional), `/precios/cambio-masivo`, `/margenes-minimos`, `/importaciones`.
- **Sin semillas** (ni IVA, ni unidades): todo se crea por ruta. Estados de concepto: `activo|descontinuado|sustituido|inactivo`.

### 3.5 INV (`/api/v1/inv`)
- Permisos `inv.existencia.consultar`, `inv.movimiento.registrar`, `inv.reserva.liberar`, `inv.negativo.autorizar`,
  `inv.conteo.ejecutar`, `inv.ajuste.{solicitar,autorizar}`, `inv.traspaso.{solicitar,autorizar,recibir}`, `inv.saldo.recalcular`.
- `/almacenes`, `/ubicaciones`, `POST /aperturas` (existencia inicial por concepto, solo si no tiene movimientos), `GET /saldos`,
  `/movimientos` (manual: `entrada_ajuste|salida_ajuste|salida_merma`), `/ajustes`, `/conteos`, `/traspasos`
  (`solicitado → autorizado|rechazado → enviado → recibido_parcial|recibido → cerrado`), `/productos-almacen` (mínimos y máximos),
  `/resurtido`, `/valuacion`, `/verificaciones`.
- `inv_movimiento` solo admite INSERT (la cuenta de operar no tiene UPDATE ni DELETE). Parámetro `inv.negativo_permitido` (sucursal, `false`).

### 3.6 COM (`/api/v1/com`)
- `/compras` (con `recepcionInmediata`), `POST /compras/{id}/recepciones` (parcial, varias veces; de más pide autorización),
  `/recepciones/{id}/corregir`, `/devoluciones`, `/requisiciones`, `/cotizaciones-proveedor`, `/ordenes`
  (`borrador → autorizada → enviada`, `cancelada|cerrada`; enviar crea la compra), `/documentos-proveedor` (crea la CxP en FIN),
  `/productos-proveedor`, `/sugerencia-compra`, `/costos-historial`. Escrituras idempotentes.
- Fechas de cliente: `fechaDocumento` y `vence` (texto `AAAA-MM-DD`, sin cota). Compra: `registrada|parcial|recibida|cerrada|cancelada`.
- COM → INV: entrada por compra, salida por corrección y por devolución a proveedor.

### 3.7 VEN (`/api/v1/ven`)
- `POST /documentos` (la venta nace `confirmada`; descuenta INV con una salida por línea; crea la CxC si es a crédito), `/cotizaciones`
  (`abierta|convertida|vencida|perdida`), `POST /documentos/{id}/cancelar`, `/devoluciones/calcular`, `/devoluciones`, `/anticipos`,
  `/reglas-descuento`, `POST /precios/calcular`. `ven_documento.fecha_local` = fecha local de `IReloj` en la zona de la empresa.
- Plazos: `ven.cancelacion_dias` vacío = solo el mismo día; `ven.devolucion_dias` vacío = sin revisión de plazo.
- Faltan por crear antes de vender: lista de precios, precios, almacén de venta (`ven.almacen_venta`), motivos.

### 3.8 POS (`/api/v1/pos`)
- `/cajas` (con `pcId` opcional de una PC activa), `POST /turnos` (fondo), `/turnos/{id}/movimientos` (`entrada|salida|retiro`),
  `/turnos/{id}/arqueo`, `/turnos/{id}/corte` (a ciegas; diferencia fuera de `pos.tolerancia_diferencia` pide autorización),
  `/turnos/{id}/reabrir`, `POST /ventas` (confirma en VEN y cobra en una transacción, varias formas de pago), `POST /cobros`
  (documento pendiente, abono de FIN o anticipo), `POST /reembolsos` (cancelación, devolución, anticipo, abono), ventas en espera.
- **Regla de día:** con un turno abierto en un día local anterior, ventas, cobros y reembolsos dan 422 `pos.turno.de_dia_anterior`.
  Cada día simulado necesita corte y cierre antes del siguiente. Un turno abierto por usuario.

### 3.9 FIN (`/api/v1/fin`)
- `PUT /creditos/{terceroId}` (línea de crédito), `/saldos-iniciales`, consultas de por cobrar, abonos y saldos a favor,
  `/por-pagar`, `POST /pagos-proveedor` (`fechaPago` del cliente, no posterior a hoy), `/saldos-favor-proveedor`.
- No hay ruta FIN para crear abonos ni documentos: la CxC nace en VEN, la CxP en COM y el abono por `POST /pos/cobros` (`fin.abono`).

### 3.10 CRM (`/api/v1/crm`)
- `/interacciones`, `/tareas`, `/etapas` (`crm.etapa.administrar`), `/oportunidades` (`abierta → ganada|perdida`), `/prospectos`
  (convertir agrega el rol `cliente`), `/embudo`, `/seguimiento`, `/indicadores`. Sin semillas de etapas ni motivos de pérdida.

### 3.11 REP (`/api/v1/rep`)
- `GET /rep`, `GET /rep/{reporte}?formato=json|xlsx|pdf`, exportaciones. Reportes de ventas, inventario, caja, cartera, márgenes y
  excepciones (nombres de detalle según el `LEEME.md`; en código se vieron cortes, cartera, existencias, márgenes, excepciones y
  devoluciones). Periodo máximo 93 días (`rep.periodo_maximo_dias`): 75 días de historial caben en una consulta.

### 3.12 FIS (`/api/v1/fis`)
- Rutas completas (comprobantes, cola, global, emisor, certificados, claves, receptores) y adaptador `cfdiexpress` apagado por omisión.
- **Por qué no entra en la demo:** el proveedor simulado solo existe en compilación Debug (candado 1) y no arranca fuera de
  `Development` o `Pruebas` (candado 2); una base con comprobantes de ambiente `simulado` no arranca fuera de esos entornos
  (candado 3); `PUT /emisor` no admite el ambiente `simulado` (candado 4). El adaptador real exige una llave de un tercero y el
  PAC no está elegido. La bandera `fis` está apagada en producción. Generar CFDI para la demo exigiría SQL en `fis_emisor` o
  romper los candados: **no se hace**. Las ventas DEMO quedan «sin comprobante» (BR-FIS-001: no se bloquea la venta).

### 3.13 AUT (`/api/v1/aut`)
- Navegación (`/vehiculos/marcas|modelos|configuraciones`, `/tipos-parte`, `/partes-referencia`), `/aplicaciones` (con revisión),
  `/referencias-cruzadas`, `/vinculos`, `/numeros-alternos`, `/versiones` (paquete ZIP de CSV; activar, descartar), `/busqueda`,
  ficha de parte, `GET|PUT /unidades/{id}/vehiculo` (VIN solo se guarda: sin decodificar ni validar 17 caracteres).
- Marcas, modelos y configuraciones **no tienen POST**: entran solo por un paquete de versión. Para la demo hay que escribir un
  paquete ZIP ficticio con el formato del `LEEME.md` de AUT (columnas exactas: pendiente de verificar en D1).

### 3.14 TAL (`/api/v1/tal`)
- Implementado: `/tecnicos`, `/bahias`, `/listas-verificacion`, `/campos-recepcion`, `/recepciones-borrador`, `POST /ordenes`,
  recepción y aceptación (firma con huella), `/ordenes/{id}/asignaciones`, PDF de recepción. Máquina de estados de 21 transiciones
  declarada (`Taller.Dominio/Orden.cs`), pero solo «abrir» (`recibida`) tiene ruta.
- Fuera: diagnóstico, presupuesto, autorización, refacciones, cierre, entrega, garantía, citas. Bandera `taller: false`.

## 4. Qué se puede generar hoy y qué no

| Se puede (rutas reales con sesión) | No se puede o no conviene |
|---|---|
| Usuarios con roles copiados de las semillas, permisos por rol | Organización, primera empresa, sucursal y administrador: solo por `primera-configuracion` (servicio de aplicación, sin ruta) |
| Catálogos CAT completos, listas y precios DEMO | Parámetros a nivel organización (sin ruta) |
| Clientes, proveedores, prospectos, condiciones y líneas de crédito | CFDI, factura global, notas de crédito (ver §3.12) |
| Almacenes, existencia inicial, ajustes, mermas, conteos, traspasos (si hay dos almacenes) | Taller más allá de la recepción (sin rutas); pantallas de taller apagadas |
| Compras con recepción parcial, corrección, devolución a proveedor, CxP y pagos | Catálogo vehicular por captura (solo por paquete ZIP) |
| Turnos, ventas con varias formas de pago, crédito, abonos, cancelaciones, devoluciones, retiros, arqueos, cortes con diferencia autorizada | Fechas pasadas sin controlar el reloj (ver el documento del reloj) |
| CRM: etapas, prospectos, oportunidades, tareas, interacciones | Enlace con la central |
| AUT: paquete de versión ficticio, vínculos y aplicaciones | |
| TAL: técnicos, bahías, órdenes recibidas con recepción (pantallas apagadas) | |

## 5. Pantallas con datos (IT-719, DEC-270; SPEC-DEMO-001 R4, R7 y R8)

Qué tabla llena cada pantalla y por qué ruta. Todo por rutas reales, con claves de idempotencia deterministas (misma semilla, mismos conteos; reanudar no duplica).
Lo que no se puede sembrar sin falsificar queda en `sinDatos` de `Datos/pantallas.json`, con su motivo (RC-17 lo exige o lo exceptúa).

| Pantalla | Tablas | Cómo se siembra |
|---|---|---|
| Crédito: saldos iniciales | `fin_saldo_inicial_carga`, `_partida`, `_reversa_operacion` | Día 0: tres clientes «del sistema anterior» entran por `POST /ter/importaciones` (con `clave_externa`, que es como FIN los reconoce); la carga por `POST /fin/saldos-iniciales` (simulada y aplicada) con 5 partidas y la reversa de una (`…/partidas/{id}/revertir`) autorizada por la persona de cartera |
| Crédito: saldo a favor de clientes | `fin_devolucion_de_abono`, `fin_saldo_favor` | Días 1 a 5 y cada nueve: el cliente abona completa su venta a crédito (`POST /pos/cobros`) y se la devuelve a saldo a favor (`POST /ven/devoluciones`, autoriza el gerente) |
| Crédito: aplicación del saldo | `fin_saldo_favor_aplicacion` | **Sin datos** hasta que el taller (IT-719 tarea 5) lo aplique a un documento con saldo por pagar: una venta a crédito da 422 `sin_saldo` |
| Crédito: saldo a favor de proveedor | `com_devolucion`, `_linea`, `fin_saldo_favor_proveedor`, `_aplicacion` | Una pieza de la compra recién recibida se devuelve al proveedor (`POST /com/devoluciones`), su nota de crédito (`POST /com/documentos-proveedor`, tipo `notaCredito`) crea el saldo a favor y `POST /fin/saldos-favor-proveedor/aplicar` lo aplica a la factura de la misma compra |
| Caja | `pos_venta_espera` | `POST /pos/ventas-espera`: un carrito cada siete días; no vence ni toca el inventario |
| Inventarios | `inv_negativo_pendiente` | Venta de contado con una pieza más de las que hay y `faltante: autorizarNegativo`; autoriza el gerente (428); la siguiente compra la regulariza |
| Inventarios | `inv_ubicacion`, `inv_conteo` | `POST /inv/ubicaciones`, `PUT /inv/productos-almacen`; un conteo cíclico cada diez días |
| Catálogo | `cat_impuesto`, `cat_equivalencia`, `cat_margen_minimo`, `cat_conversion_unidad` | `POST /cat/impuestos`, `…/conceptos/{id}/equivalencias`, `PUT /cat/margenes-minimos`, `PUT /cat/unidades/{id}` |
| Terceros, CRM, Compras | `ter_tipo_unidad`, `crm_segmento`, `com_producto_proveedor` | `POST /ter/tipos-unidad`, `POST /crm/segmentos`, `POST /com/productos-proveedor` |
| Administración | `core_modulo_habilitado` | Se deshabilita y vuelve a habilitar cada módulo **opcional** (12); CORE y SYN son obligatorios y no llevan fila |
| Administración | `core_aviso`, `_lectura` | Al final del historial corre una vez `crm.tareas.revisar` (apagada en el anfitrión) con el reloj del generador; el vendedor lee un aviso por `POST /core/avisos/{id}/leer` |
| Administración | rol «Responsable de cartera» | Rol propio de la demo, con solo `fin.saldo_inicial.cargar` y `…autorizar_reversa`, asignado a la administrativa: pedir y autorizar la reversa exigen dos personas distintas con esos permisos |
| Taller | listas de verificación, respuestas, pruebas de calidad, sustituciones, surtido | Pendiente de IT-718 (tarea 5) |
| **Sin datos** | `tal_cita`, `core_licencia`, `core_licencia_tiempo`, `inv_traspaso_entrante`, `_linea` | Sin escritor (citas), licencia firmada por el fabricante (no se inventa) o evento de otra sucursal por SYN (no se simula) |
