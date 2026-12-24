# Diseño: restauración de una sucursal (IT-667, P-12) y fusión de terceros (IT-668, P-19)

Fecha: 2026-12-23. Para la decisión D9 de Ortega. **Es una propuesta: no decide nada.** Autor: planificador Opus (sesión de solo lectura), guardado por el coordinador refac4. Lectura de `origin/main` `c49bbf692`. No se corrió ninguna prueba.
Fuentes: IT-667, IT-668, `pendientes-por-construir.md`, `pendientes-por-modulo-y-plan-de-reparto-2026-12-22.md` (P-12, P-18, P-19, D9), SPEC-SYN-002 §4, §5, §7.3, §8.3, §8.8, §8.9, §9.1, SPEC-TER-001 §2 y §6.1, FR-TER-008, BR-TER-001, ADR-009, ADR-016, ADR-017.

## Parte 1. Restauración de una sucursal (IT-667)

### 1.1 Qué hay hoy
- IT-649 baja y guarda: `RecuperarDelCentral` (`Sincronizacion.Aplicacion/RecuperacionEnLaSucursal.cs`) guarda los sobres **originales** de épocas anteriores en `syn_bandeja_entrada` (`recibido`) y no los aplica. `AplicacionDeLaRecuperacion.cs` no existe.
- `GET /recuperacion` devuelve el cuerpo **tal como lo publicó la sucursal**, no la copia de las tablas del central. Lo que se pierde al restaurar depende de lo que **lleva el evento**.
- Corrección a `pendientes-por-construir.md`: en la sucursal **sí están registrados** los aplicadores de TER, COM, FIN, CRM, FIS, TAL, VEN, POS, INV y CAT (cada `XModulo.Registrar` llama a `RegistrarParaElCentral`). Lo que falta: **ningún aplicador devuelve el dato a su dueño**, y la tarea que aplica (`AplicacionEnElCentral`, `CatalogoDeAplicadores`) solo la monta el central.

### 1.2 Inventario de lo que se pierde (rutas bajo `refaccionarias-platform/src/backend/Modulos/`)
**Familia 1: el aplicador arma la fila desde el cuerpo (sin `filas`) y pierde datos.**
| Módulo | Aplicador | Qué pierde o deforma |
|---|---|---|
| VEN | `Ventas/Ventas.Aplicacion/Sincronizacion/AplicadorDeVentas.cs` | `observaciones`, `precio_manual`, `descuento_regla_id` nulos; `huella` en ceros; renglones de impuesto y autorización con id nuevo (líneas 195 y 205) |
| VEN | `.../AplicadorDeCotizacionesYAnticipos.cs` | Lo mismo en cotizaciones; en anticipos queda nulo un dato que no viaja |
| POS | `Caja/Caja.Aplicacion/Sincronizacion/AplicadorDeCaja.cs` | No viajan `pos_corte_intento`, copias de abonos y anticipos cobrados ni ventas en espera; renglones del corte con id del central |
| INV | `Inventarios/Inventarios.Aplicacion/Sincronizacion/AplicadorDeInventarios.cs` | La secuencia la asigna quien aplica; en traspasos y solicitudes escribe **también la copia del receptor**; registra cambios de red para otras sucursales (eco) |
| CAT | `Catalogo/Catalogo.Aplicacion/Sincronizacion/AplicadorDeCatalogo.cs`, `AplicadorDePrecioDeSucursal.cs` | Solo concepto creado y precios; `creado_por` del precio de sucursal nulo |
| TER | `Terceros/Terceros.Aplicacion/Sincronizacion/AplicadorDeTerceros.cs` | Foto completa (correcto), pero la envoltura registra cambios para otras sucursales: eco |

**Familia 2: copian `filas` (§7.3) con reglas pensadas para el central.** COM (D1 IT-662: «queda el del central»), FIN (conserva la línea de crédito del central; no viajan candados ni saldos iniciales), CRM (tablas de solo inserción no se actualizan), TAL (no viajan borrador de recepción ni cita), FIS (no viajan cola, bitácora, XML sellado ni certificados; **no se propone nada fiscal**).

**Familia 3: sin aplicador o que no se debe aplicar en la sucursal.** CORE (solo `core.sesion.registrada`; `core.autorizacion.resuelta` sin aplicador); `IFolios` (`Core/Core.Contratos/Transversales.cs:31`) solo tiene `SiguienteAsync`: falta avanzar la serie al máximo recuperado; SYN PCs y contraseñas de mostrador = **tema de autorización, pendiente (DEC-301)**; AUT y REP informativos (DEC-299).

### 1.3 Opciones
- **A. Eventos de copia completa (`filas`) en VEN, POS, INV y CAT, y un restaurador del dueño por módulo.** Patrón de `EventosConFilasDeCompras`. Un contrato `IRestauradorDeEvento` (Core.Contratos): copia las filas propias por id, no publica, no registra cambios, no escribe la copia de otra sucursal. SYN arma `AplicacionDeLaRecuperacion` reutilizando orden, claves y transacción por operación de `AplicacionEnElCentral`. Costo alto (8 a 10 fichas M; VEN e INV pesadas, el aplicador de INV tiene 947 líneas). Riesgo: tamaño del evento (tope 1 MiB, IT-680) y una lectura más en la transacción del mostrador; eventos publicados antes de desplegar siguen incompletos. El central también gana (deja de guardar nulos, cumple §7.3). Prueba: ida y vuelta por módulo (operar, respaldar, operar más, restaurar, recuperar, aplicar, comparar fila por fila) y conciliación §8.10.
- **B. Respaldo y central solo para el hueco, con los aplicadores de hoy.** 3 a 4 fichas. Se pierden datos reales (huella en ceros, precios manuales, reglas de descuento; en INV la copia del receptor en la base del emisor). Impacto en flujo normal: ninguno.
- **C. Respaldo continuo local (binlog o réplica en otro disco) y A reducido.** Es de operación y equipo, decisión de Ortega. No se verificó si el binlog está encendido en el instalador.

### 1.4 Recomendación
**A por etapas, con C como mejora de operación si Ortega la aprueba.** §7.3 ya exige el evento completo y VEN, POS, INV y CAT son las excepciones; el patrón existe y está probado en COM, FIN, CRM, TAL y FIS; respeta inventario y dinero como hechos copiados (sin recalcular), idempotencia por id, restaurar no publica, y el núcleo no conoce el giro. B solo si Ortega acepta perder las columnas de 1.2.

### 1.5 Fichas propuestas
| # | Ficha | Tamaño | Reserva probable | Quién |
|---|---|---|---|---|
| R0 | Enmienda de SPEC-SYN-002 §8.9 y §13: `IRestauradorDeEvento`, lista por módulo, «sin eco» | S | SPEC-SYN-002 | Coordinador |
| R1 | CORE: `IFolios.AvanzarHastaAsync(sucursal, tipo, numeroUsado)` (`siguiente = max(siguiente, usado+1)`, idempotente) | S | `Core/Core.Contratos/Transversales.cs`, `Core.Aplicacion/Transversales/Folios.cs`, prueba | VPS |
| R2 | CAT: `filas` en concepto creado y precios | S | `Catalogo/.../Sincronizacion/*`, `CatalogoModulo.cs` | OpenCode |
| R3 | POS: `filas` en `pos.*` (incluye corte con ids) | M | `Caja/.../Sincronizacion/*`, `CajaModulo.cs` | OpenCode |
| R4 | VEN: `filas` en documento, cotización, anticipo, devolución | M | `Ventas/.../Sincronizacion/*`, `VentasModulo.cs` | VPS |
| R5 | INV: `filas` con copia propia; separar la copia del receptor | M/L | `Inventarios/.../Sincronizacion/*` | VPS |
| R6 | SYN: `AplicacionDeLaRecuperacion` y comando `aplicar-recuperacion` | M | Reserva de IT-667 más `Core/Core.Contratos/Sincronizacion.cs` | VPS |
| R7 | Restauradores de COM, FIN, CRM, TAL, FIS (copia de filas como dueño; FIS solo copia) | M | `*/Sincronizacion/*Restaurador*.cs` | OpenCode |
| R8 | Restauradores de VEN, POS, INV, CAT, TER (tras R2 a R5) | M | ídem | VPS |
| R9 | Prueba de extremo a extremo y de 72 h (P-12); conciliación §8.10 cuadra | M | `Pruebas/Integracion/Sincronizacion/Central/RestauracionDeExtremoAExtremoPruebas.cs` | VPS (CI) |

Dependencias: R0 primero; R1 y R2 a R5 en paralelo; R6 necesita R1; R7 necesita R6; R8 necesita R2 a R6; R9 al final. Cuello de botella: la CI (DEC-298).

### 1.6 Mutaciones que deben morir (además de las 5 de IT-667)
VEN restaurado deja nula `observaciones` o `precio_manual`; la `huella` restaurada no es la original (el reintento duplica la venta); INV restaurado escribe la copia del receptor en la base del emisor; restaurar registra cambios o escribe en `syn_bandeja_salida`; la serie de folio queda abajo del máximo o retrocede; un movimiento de inventario restaurado se suma dos veces; FIN restaurado conserva «la línea del central»; el decorador de `filas` lee fuera de la transacción del hecho.

## Parte 2. Fusión de terceros (IT-668 alcance 3, P-19; resto de P-18)

### 2.1 Qué hay hoy
- TER no tiene fusión (SPEC-TER-001 §2: «Fusión de duplicados (V1)»); FR-TER-008 pide fusionar conservando el historial. No hay columna, estado, evento ni ruta.
- La llave `uq_ter_tercero_empresa_id_identificador_fiscal_clave` (`database/migrations/ter/0001…sql:61`) impide dos fichas con el mismo RFC. En eventos, `AplicadorDeTerceros` manda el choque a revisión (línea 115); en la línea base se rechaza **todo el bloque** (IT-657). SPEC-SYN-002 §9.1 pide: «se aceptan los dos y se marcan como posible duplicado».
- Efecto escondido: 20 llaves foráneas de COM, FIN, CRM y FIS apuntan a `ter_tercero (id)`. Si el tercero no entra al central, los eventos de FIN y COM de ese cliente quedan en `Falta(ter.tercero)` y a las 24 h van a revisión: el crédito y las cuentas por cobrar de ese cliente se detienen en el central.
- **Hallazgo (edición local conservada, IT-668 D1):** la sucursal conserva su versión y deja solo bitácora (`CambiosDeTerceros.cs`). En el central, una foto con la **misma** versión y otro contenido se ignora en silencio (`AplicadorDeTerceros.cs:216`, `Version(c) <= escrito.Version`). Dos ediciones nacen de la misma versión y suben a v+1: gana la primera que llega y la otra se pierde allí mientras su sucursal la conserva: **las copias quedan distintas para siempre**, sin revisión. Los eventos de TER no llevan `versionAnterior` (solo CRM, `Crm.Aplicacion/Comun.cs:96`). Sacado de leer el código; sin prueba.

### 2.2 Modelo
- **M1 (recomendado): redirección sin reescribir.** `ter_tercero.fusionado_en_id` (nula) y estado `fusionado` (se amplía el CHECK); tabla de rastro de solo inserción `ter_tercero_fusion` (id, empresa, anterior, vigente, motivo, quién, cuándo, `operacion_id`). El anterior no se borra ni se edita en sus documentos (FR-TER-008; dinero no se edita). TER expone `ITerceros.VigenteAsync(id)` y `GrupoAsync(id)`; los lectores (vista única, saldo consolidado, CRM) leen el grupo.
- M2: reescribir llaves foráneas. **Descartada**: edita documentos de dinero, TER escribiría tablas de FIN/VEN/FIS (rompe fronteras) y las sucursales sin conexión usarían ids viejos.
- M3: solo marcar el duplicado. Lo mínimo; no cumple FR-TER-008.

**Llave única (P-18):** K1 (recomendado) columna generada `clave_fiscal_unica = IF(posible_duplicado = 1 OR estado = 'fusionado', NULL, identificador_fiscal_clave)` y la llave única pasa a esa columna: la captura local sigue bloqueada por RFC, el central acepta el segundo con `posible_duplicado = 1` (eventos y línea base) y lo manda a una bandeja de duplicados; cumple §9.1 y destraba FIN y COM. K2: dejar la llave y mandar a revisión (corrigiendo la línea base); mantiene el bloqueo de FIN y COM. K3: unir solo por RFC sin persona: contra §9.1.

### 2.3 Efectos de la fusión
- **Ventas:** los documentos pasados conservan cliente y `cliente_nombre` (foto). Una sucursal que aún no recibe la fusión puede vender al anterior; se acepta (el hecho manda, §4.5) y los reportes agrupan. Tras recibirla, POS y VEN buscan solo al vigente.
- **Crédito (FIN):** una línea por id; dos fichas pueden tener dos líneas. Las cuentas por cobrar no se mueven; el saldo consolidado suma el grupo. Aplicar un abono del vigente a un documento del anterior requiere cambio en FIN. El límite resultante es decisión de Ortega.
- **CRM:** interacciones, tareas y oportunidades conservan su id; la línea de tiempo lee el grupo; oportunidades abiertas repetidas se marcan, no se cierran solas.
- **Unidades:** el historial de propietarios no cambia; pasar la propiedad vigente se haría con `ter.unidad.propietario_cambiado` en la misma transacción, si se decide.
- **FIS:** los comprobantes emitidos no cambian. Qué datos fiscales usa el siguiente CFDI: **no se propone** (decide Ortega o el contador).
- **COM (proveedores):** mismo modelo; puede chocar la llave única de producto-proveedor. Si también se fusionan proveedores en V1, lo decide Ortega.
- **Sincronización:** evento `ter.tercero.fusionado {anteriorId, vigenteId, version}` en la misma transacción; sus `Claves` son los dos terceros; idempotente por `anteriorId`; baja por el flujo de cambios (§8.8). Un evento posterior que cite al anterior se aplica a su ficha y, si es edición, va a revisión («edición sobre fusionado»).
- **Edición local conservada:** **E1** (recomendada): el central manda a `syn_revision` la versión igual con contenido distinto en vez de ignorarla; la persona elige y lo elegido baja con v+1, así todo converge. **E2**: por campo con `versionAnterior` (§9.1), después; pide subir el evento de TER.

### 2.4 Recomendación
M1 + K1 + E1. La fusión la hace una persona en el central (portal), con un permiso nuevo de alcance de empresa. La sucursal no fusiona en V1, para que dos sucursales no fusionen distinto sin conexión.

### 2.5 Fichas propuestas
| # | Ficha | Tamaño | Reserva probable | Quién |
|---|---|---|---|---|
| T0 | Enmienda de SPEC-TER-001 (fusión en V1) y detalle de SPEC-SYN-002 §9.1 | S | las dos especificaciones | Coordinador |
| T1 | Misma versión con otro contenido → revisión en el central (E1) | S | `AplicadorDeTerceros.cs`, `CambiosDeTerceros.cs`, prueba | OpenCode |
| T2 | Migración `ter/00xx`: estado `fusionado`, `fusionado_en_id`, `posible_duplicado`, columna generada y cambio de la llave única (K1) | M | `database/migrations/ter/` | VPS (se migra primero el central) |
| T3 | Aceptar el duplicado con marca en eventos y línea base (no rechazar el bloque) | M | `AplicadorDeTerceros.cs`, `LineaBaseDeTerceros.cs`, pruebas | VPS |
| T4 | `FusionarTerceros` en el central, evento, `ITerceros.VigenteAsync/GrupoAsync`, ruta del portal | M | `Terceros/*`, `Terceros.Contratos/DeclaracionTerceros.cs` | VPS |
| T5 | Aplicadores de la fusión: central y cambio en la sucursal | M | `Terceros.Aplicacion/Sincronizacion/*` | VPS |
| T6 | FIN: saldo por grupo y abono dentro del grupo (tras la pregunta 6) | M | `Finanzas/*` | VPS |
| T7 | Portal: bandeja de duplicados y fusionar | M | `bibliotecas/portal/pantallas/` | OpenCode |
| T8 | Lecturas por grupo en vista única, CRM y VEN | S/M | lecturas de cada módulo | OpenCode |

Mutaciones: la fusión deja vigentes a los dos; reescribe el `tercero_id` de una venta o abono; aplicar dos veces crea otra fila de rastro; la fusión baja a otra empresa; una captura local con RFC repetido entra (K1 no debe abrir ese hueco); un duplicado en la línea base rechaza el bloque; la misma versión con otro contenido se ignora sin revisión; una fusión que llega antes que el `creado` del anterior se aplica.

## Preguntas que solo Ortega puede contestar
1. Al restaurar, ¿hay que recuperar exactamente observaciones, precio manual, regla de descuento y huella (A), o basta con importes y folios (B)?
2. ¿Se invierte en un respaldo continuo local (opción C: disco, equipo, guion de instalación)?
3. Restauración sin internet (N5): ¿cuántos folios se saltan y quién autoriza el salto?
4. PCs y contraseñas de mostrador del día perdido: pendientes con los temas de autorización (DEC-301); no se proponen.
5. Fusión: ¿solo en el central o también en la sucursal? ¿Qué rol fusiona? ¿Se puede deshacer?
6. Crédito tras la fusión: ¿qué límite queda (el del vigente, la suma, el mayor u otro)?
7. ¿Las unidades del anterior pasan al vigente? ¿Se fusionan también los proveedores en V1?
8. Duplicado por RFC en el central: ¿aceptar con marca (K1) o mandar a revisión (K2)?
9. Ediciones en dos lados: ¿basta con revisión (E1) o se quiere ya por campo (E2)?
10. FIS tras restaurar o fusionar (certificados, datos del receptor): con Ortega o el contador; no se propone nada.

## Lo que no se pudo verificar
Si la cuenta de operar de la base de la sucursal tiene permisos para las escrituras de restauración (CRM y TAL citan tablas de solo inserción); si tras restaurar `syn_version_recibida` retrocede y se vuelven a bajar versiones activas; si `core.autorizacion.resuelta` termina en revisión `sinAplicador` en el central; cuánto crecen los eventos de VEN, POS e INV con `filas` frente al tope de 1 MiB y la latencia en el mostrador; si el binlog está encendido en el instalador; la divergencia de 2.1 salió de leer el código, sin prueba. No se corrió ninguna prueba ni la CI.
