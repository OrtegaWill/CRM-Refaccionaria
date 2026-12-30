# Arquitectura modular

Fase 3 — 2026-11-29 — Estado: línea base (DEC-056); ADR-001 y ADR-005 aceptados (DEC-059)

## 1. Módulos

Se confirman los 14 módulos de la propuesta de la Fase 1, con dos ajustes: los almacenes pertenecen a INV y las cajas a POS (DEC-055), y la unidad del cliente pertenece a TER (DEC-054).

| Código | Módulo | Clase | Entrega inicial | Carpeta de ficha |
|---|---|---|---|---|
| CORE | Núcleo empresarial | Transversal, siempre activo | E1 | `06-modules/core` |
| SYN | Dispositivos y sincronización | Transversal, siempre activo (dispositivos); sincronización opcional | E1 / V1 | `06-modules/sincronizacion` |
| TER | Terceros | General, base | E1 | `06-modules/terceros` |
| CAT | Catálogo comercial | General, base | E1 | `06-modules/catalogos` |
| INV | Inventarios | General | E1 | `06-modules/inventarios` |
| COM | Compras | General | E1 | `06-modules/compras` |
| VEN | Ventas | General | E1 | `06-modules/ventas` |
| POS | Punto de venta y caja | General | E1 | `06-modules/pos` |
| FIN | Finanzas operativas | General | E1 | `06-modules/finanzas` |
| CRM | Relación con clientes | General, opcional | E1 | `06-modules/crm` |
| REP | Reportes | Transversal de lectura | E1 | `06-modules/reportes` |
| FIS | Fiscal México | Localización | E1 | `06-modules/fiscal-mx` |
| AUT | Extensión automotriz | Extensión de giro | E1 | `06-modules/automotriz` |
| TAL | Taller y servicio | Operativo de giro | E2 | `06-modules/taller` |

La estructura de carpetas del prompt tenía `clientes` y `proveedores` separados; aquí son un solo módulo (`terceros`) porque son una sola entidad con roles (BR-TER-001). Se agregan `sincronizacion`, `fiscal-mx` y `automotriz`, que no estaban en la lista original.

## 2. Reglas de dependencia

1. Un módulo solo usa de otro sus **contratos**: interfaces de servicio, eventos y datos de intercambio. Nunca sus entidades, sus tablas ni sus clases internas.
2. Las dependencias obligatorias forman un grafo sin ciclos (sección 3).
3. Una **integración opcional** se hace por evento o por un contrato cuya implementación puede estar ausente. El módulo que publica no conoce a quien escucha.
4. El núcleo no depende de ningún módulo. Los módulos generales no dependen de localizaciones ni de extensiones de giro.
5. En la base de datos, una llave foránea entre módulos solo se permite en el sentido de una dependencia obligatoria. Las referencias a "documento de origen" son genéricas (tipo e identificador) y se validan en la aplicación.
6. Dentro de una operación que debe ser atómica (una venta), los módulos participantes comparten la misma transacción de base de datos (ADR-005).
7. Estas reglas se verifican con pruebas automáticas de arquitectura (NFR-MAN-01).

## 3. Grafo de dependencias obligatorias

```mermaid
flowchart BT
    CORE
    SYN --> CORE
    TER --> CORE
    TER --> CAT
    CAT --> CORE
    INV --> CAT
    COM --> TER
    COM --> INV
    VEN --> TER
    VEN --> CAT
    POS --> VEN
    FIN --> TER
    CRM --> TER
    FIS --> VEN
    AUT --> CAT
    AUT --> TER
    TAL --> TER
    TAL --> CAT
    TAL --> VEN
    REP --> CORE
```

Orden de construcción que resulta: CORE → SYN, CAT → TER → INV, AUT, FIN, CRM → COM, VEN → POS, FIS → TAL. REP crece con cada módulo.

Cambios respecto de la Fase 1: `TAL → AUT` deja de ser obligatoria (la unidad genérica está en TER) y `TAL → INV` pasa a ser opcional por empresa (un taller que solo vende mano de obra). `VEN → INV` y `VEN → FIN` siguen siendo opcionales.

## 4. Matriz de dependencias

| Origen | Depende de | Tipo | Motivo | Datos intercambiados | Si el módulo del que depende está deshabilitado |
|---|---|---|---|---|---|
| TER | CAT | Obligatoria, solo por contrato (DEC-115) | Validar la lista de precios de las condiciones del tercero; CAT nunca consulta a TER | Id de lista de precios | No aplica: CAT es base |
| CRM | TER | Obligatoria | Toda interacción es sobre un tercero | Tercero, contactos | No aplica: TER es base |
| CRM | VEN | Opcional (eventos) | Seguimiento de cotizaciones | Cotización creada, convertida, vencida, perdida | El CRM funciona sin lista de cotizaciones |
| CRM | TAL | Opcional (eventos) | Seguimiento de presupuestos y recomendaciones | Presupuesto rechazado, recomendación registrada, orden entregada (tareas automáticas: V1, DEC-209 D19; en E2, la lista de seguimiento de SPEC-TAL-005; SC-026) | Sin esos disparadores |
| CRM | INV | Ninguna | D-15 exige que el CRM funcione sin inventarios | — | — |
| VEN | TER | Obligatoria | Todo documento tiene cliente | Cliente, condiciones comerciales | No aplica |
| VEN | CAT | Obligatoria | Las líneas son conceptos del catálogo | Concepto, precio, impuestos | No aplica |
| VEN | INV | Opcional por empresa | Validar existencia y dar salida | Disponible; solicitud de salida y de entrada por devolución; existencia en otras sucursales (`IExistenciaEnRed`, solo lectura, con fecha) | Ventas no valida ni mueve existencias (empresa de servicios) |
| VEN | FIN | Opcional | Venta a crédito, saldos a favor | Crédito disponible; documento por cobrar | Solo ventas de contado; devoluciones solo con reembolso |
| POS | VEN | Obligatoria | La caja cobra documentos de venta | Documento, importe por cobrar | No aplica |
| POS | FIN | Opcional | Cobro de abonos | Documento por cobrar, abono | La caja no cobra abonos |
| FIS | VEN | Obligatoria | Se factura un documento de venta | Documento, líneas, impuestos, cliente | No aplica |
| FIS | TER | Obligatoria (transitiva) | Datos fiscales del receptor | Identificador fiscal | No aplica |
| FIS | FIN | Opcional (contrato C7; DEC-349, Aprobada; IT-1348) | FIN debe saber si una venta ya está facturada antes de dar el descuento por liquidación, y FIS debe conocer ese descuento para facturar por `Total − D`. FIS **implementa** el puerto `IFacturacionDeVentas` que declara `Finanzas.Contratos`; sustituye al C6 propuesto | Estado de facturación por venta (neutro, referencia opaca); registro y reversa del descuento. **Ampliado por DEC-353:** importe pendiente de facturación, y el evento fiscal de cada abono confirmado y de su reversa (hechos neutros; FIS calcula la distribución) | Sin implementación (FIS nunca instalado), FIN trata toda venta como sin facturar y el abono funciona como hoy; FIS deshabilitado o estado desconocido: se niega el descuento. El abono no se bloquea y FIN no guarda estado fiscal; al habilitarse, FIS recupera los abonos por consulta idempotente (propuesta de DEC-353) |
| FIN | FIS | Ninguna en compilación (§2 regla 4) | En ejecución **FIN consulta a FIS** por C7, a través del puerto que FIN declara; FIN no referencia `Fiscal.*` ni lee tablas `fis_*` | — | — |
| POS | FIN | Implementa un puerto de FIN (contrato C8; DEC-356 punto 4, aprobado; borrador del contrato) | FIS necesita las formas de pago de cada abono y **FIN no las conoce** | `IFormasDePagoDeAbonos` (`Finanzas.Contratos`, neutro): por `PagoIds`, forma y importe neto. Lo implementa POS sobre `pos_pago`; FIN no importa de POS y nadie lee tablas ajenas | Sin POS no hay abonos y no se llama. Hoy POS escribe `pos_pago` después de registrar el abono (`Caja/Caja.Aplicacion/Abonos.cs:209-226`): FIS resuelve las formas al armar |
| INV | CAT | Obligatoria | Los movimientos son de productos | Producto, unidad | No aplica |
| COM | TER | Obligatoria | Toda compra tiene proveedor | Proveedor, condiciones | No aplica |
| COM | INV | Obligatoria para productos | La recepción genera entradas | Solicitud de entrada, costo | Compras solo de servicios y gastos |
| COM | FIN | Opcional | Cuentas por pagar | Documento por pagar | La compra no genera adeudo en el sistema |
| AUT | CAT | Obligatoria | Agrega datos al producto | Producto | No aplica |
| AUT | TER | Obligatoria | Agrega datos de vehículo a la unidad | Unidad | No aplica |
| AUT | INV | Opcional | Mostrar existencia en la ficha | Disponible; existencia en otras sucursales (`IExistenciaEnRed`, solo lectura, con fecha) | La ficha no muestra existencia |
| TAL | TER | Obligatoria | Toda orden tiene cliente y unidad | Cliente, unidad | No aplica |
| TAL | CAT | Obligatoria | Mano de obra y refacciones son conceptos | Servicio, producto, precio | No aplica |
| TAL | VEN | Obligatoria | Presupuesto con reglas de precio; documento comercial; anticipos | Cálculo de precio y descuento; creación del documento | No aplica: sin ventas no se habilita el taller |
| TAL | INV | Opcional por empresa | Reserva, consumo y devolución | Reservas y movimientos referidos a la línea de la orden | El taller no controla refacciones del almacén |
| TAL | AUT | Opcional | Datos de vehículo y búsqueda por compatibilidad | Configuración vehicular de la unidad | La unidad se describe con datos generales |
| TAL | CRM | Opcional (eventos) | Seguimiento | Eventos de la orden (tareas automáticas: V1, DEC-209 D19; en E2, la lista de seguimiento de SPEC-TAL-005; SC-026) | Sin tareas automáticas |
| TAL | FIS | Ninguna directa | La factura se emite sobre el documento de venta | — | — |
| REP | Todos | Opcional (lectura) | Consultas publicadas por cada módulo (COM: `IConsultasCompras`; TER: `ITerceros.NombresAsync`, IT-466; FIN: `IConsultasPorPagar`, IT-469; TAL: `IConsultasTaller`, IT-581) | Vistas de lectura | El reporte de ese módulo no está disponible |
| SYN | Todos | Opcional (eventos) | Lee la bandeja de salida común | Eventos | Sin sincronización |

**Nota sobre C7 (DEC-349).** No es el patrón de C2: en C2 el puerto lo declara VEN, que no es ni el consumidor (FIS) ni el proveedor (POS). En C7 el puerto lo declara el **consumidor** (FIN) y lo implementa el **proveedor** (FIS). Es una excepción **acotada a puertos neutros** (sin términos fiscales ni de giro en `Finanzas.Contratos`), que no crea ciclo: la única arista de compilación es FIS → FIN. Las operaciones del puerto corren en la transacción del llamador (ADR-005; §2 regla 6), con el orden de bloqueos `ven_documento` → FIS → FIN de IT-1348 §8.

**C7 ampliado (DEC-353, 2026-12-30; no se programa hasta su especificación).** Se agrega una operación: cada aplicación de un abono confirmado en FIN (abono + documento de venta), y su reversa, genera en FIS un evento fiscal trazable e idempotente por (`abonoId`, `documentoVentaId`), en la misma transacción. Contenido mínimo: identificadores del abono y de la venta, fecha e importe del pago, tipo de operación fiscal, distribución por conceptos e impuestos, estado de procesamiento y relación con el CFDI o el complemento. **Propuesta del coordinador:** FIN pasa solo hechos neutros y FIS deriva el tipo y calcula la distribución, porque conoce claves y tasas. La arista y el sentido no cambian: FIS → FIN opcional, sin ciclo, el puerto sigue declarado por el consumidor y sin términos fiscales en `Finanzas.Contratos`, y se mantiene el mismo orden de bloqueos. Como no hay entrega local de eventos entre módulos, el «evento» es una operación del puerto que FIS guarda en su propia tabla (SPEC-FIS-001 §6.1 punto 7; SPEC-FIN-001 §15.13). **Propuesta del coordinador**, sin FIS: el abono no se bloquea y FIN no guarda estado fiscal, porque el abono y sus aplicaciones ya son datos de FIN. Al habilitarse, FIS recupera los abonos desde su fecha de habilitación con una consulta idempotente (abono + documento), una lectura neutra de `Finanzas.Contratos` que implementa FIN. Así **C5 queda absorbido por C7**. Los abonos anteriores a la habilitación quedan pendientes de validación del contador. La clasificación de la operación (nominativa o público en general) no viaja a FIN: se queda en FIS (§2 regla 4). Historial: C6 (sustituido) y C7 de DEC-349, sin cambio en lo ya aprobado.

**C8 y C1 ampliado (DEC-356, 2026-12-30; borrador, no se programa hasta IT-1363 y SPEC-FIS-005 aprobadas).** C8 se declara en `Finanzas.Contratos` y lo implementa POS, que ya depende de FIN (fila POS → FIN): la misma arista, sin ciclo; FIN entrega a FIS los `PagoIds` en la operación 3 de C7 y FIS obtiene las formas por C8. C1 (`IDocumentosParaIntegracion`, FIS → VEN) agregaría el dato neutro `ComprobanteANombre` (**propuesta por aprobar**, SPEC-FIS-005 §5.1): VEN no interpreta nada fiscal (regla dura 2). La operación 3 de C7 nunca rechaza un abono por motivo fiscal (DEC-356 punto 2).

Las diez dependencias que D-15 §3.3 pide analizar están en la matriz: CRM → clientes, ventas → inventarios, ventas → finanzas, taller → clientes, taller → vehículos (TER para la unidad, AUT opcional), taller → inventarios, taller → ventas, taller → CRM, compras → inventarios y compras → proveedores.

## 5. Cómo se evita la dependencia circular entre ventas, inventarios y taller

- **Ventas no conoce al taller.** El documento de venta tiene dos datos genéricos: `origen_tipo` y `origen_id`, y cada línea tiene la marca `surtida_por_origen`. Ventas no interpreta el origen; solo lo guarda (FR-VEN-014, FR-VEN-015).
- **Inventarios no conoce al taller ni a ventas.** El movimiento y la reserva tienen `documento_tipo`, `documento_id` y `linea_id` genéricos. INV ofrece operaciones; quien las llama es dueño del significado.
- **El taller llama a ambos** a través de sus contratos: reserva y consumo en INV; creación del documento en VEN.
- **Ventas tampoco conoce a la caja.** La venta de mostrador con cobro la orquesta POS, que depende de VEN: confirma el documento por el contrato de VEN y registra el pago en la misma transacción.
- **El regreso no depende de un evento.** VEN publica "documento pagado" y no sabe quién escucha. En E2 TAL no lo escucha: al entregar pregunta a VEN el saldo del documento, con el documento bloqueado (SPEC-TAL-004 §6.1; SPEC-TAL-001 §F; SC-026).

## 6. Habilitación de módulos

| Regla | Detalle |
|---|---|
| Registro | Cada módulo declara: código, dependencias obligatorias, permisos, parámetros, eventos que publica y que escucha, opciones de menú |
| Habilitar | Solo si las dependencias obligatorias están habilitadas en el mismo alcance (BR-CORE-008) |
| Deshabilitar | Solo si ningún módulo habilitado lo requiere y no hay procesos abiertos (turnos, órdenes, traspasos). Los datos se conservan y siguen consultables |
| Efecto | El módulo deshabilitado no expone rutas de escritura ni opciones de menú; sus rutas de lectura histórica permanecen |
| Datos | Las tablas de todos los módulos existen siempre. Habilitar no es instalar: es permitir. Así no hay migraciones condicionales. Por eso `uq_core_organizacion_nombre` se quita en todas las bases, no solo en el central: una sucursal tiene una sola organización (SC-034) |
| Alcance | Por empresa y por sucursal |

La habilitación no esconde dependencias: una función que necesita otro módulo declara esa dependencia como obligatoria o tiene un comportamiento definido cuando falta (columna final de la matriz).

## 7. Eventos entre módulos

Un evento describe un hecho ocurrido. Se publica dentro de la transacción que lo produce; se entrega a los módulos locales que lo escuchan después de confirmarla, y queda en la bandeja de salida para la sincronización (ADR-009).

| Evento | Publica | Escuchan (opcional) |
|---|---|---|
| Tercero creado, actualizado, fusionado | TER | CRM, FIS |
| Precio cambiado | CAT | — (sincronización) |
| Movimiento registrado; saldo bajo mínimo; reserva liberada | INV | COM (resurtido), TAL (línea en espera; en E2 TAL no escucha: usa la tarea de reservas, SPEC-TAL-003; SC-026) |
| Recepción registrada | COM | FIN (por pagar), TAL (compra dirigida, V1) |
| Cotización creada, convertida, vencida, perdida | VEN | CRM |
| Documento de venta confirmado, cancelado, devuelto | VEN | FIN, FIS, REP |
| Documento pagado | VEN (al recibir de POS el importe aplicado) | FIN; TAL no en E2 (pregunta el saldo al entregar; SC-026) |
| Turno cerrado | POS | FIN (tesorería, V1) |
| Comprobante timbrado, cancelado | FIS | — |
| Orden abierta, presupuestada, autorizada, rechazada, terminada, entregada, cancelada | TAL | CRM (tareas automáticas: V1, DEC-209 D19; en E2, la lista de seguimiento de SPEC-TAL-005; SC-026), REP |
| Recomendación registrada | TAL | CRM (tareas automáticas: V1, DEC-209 D19; en E2, la lista de seguimiento de SPEC-TAL-005; SC-026) |

Regla: un evento nunca es el único medio para un efecto que debe ser atómico. La salida de inventario de una venta se hace por llamada directa dentro de la transacción, no por evento.

## 8. Estructura del código

Estructura real desde la iteración IT-001 (2026-11-30). Lo marcado "previsto" aún no existe.

```text
src/backend/
  Plataforma.sln                solución única
  global.json                   versión del SDK
  Directory.Build.props         convenciones de compilación; advertencias como errores
  Directory.Packages.props      versiones de paquetes centralizadas
  LEEME.md                      guía de arranque local
  desarrollo/                   base de datos de desarrollo en contenedor y variables de ejemplo
  Anfitrion.Sucursal/           arranque en modo sucursal: carga de módulos, correlación, registro de acceso, errores
  Anfitrion.Central/            previsto: arranque en modo central (V1)
  Compartido/                   tipos básicos, resultado, reloj, identificadores,
                                declaración de módulo y ejecutor de migraciones
  Modulos/
    Core/
      Core.Contratos/           lo único visible para otros módulos
      Core.Aplicacion/
      Core.Dominio/
      Core.Infraestructura/
      Core.Api/
    Terceros/ … Taller/         previsto: misma forma
  Pruebas/
    Unitarias/
    Arquitectura/               verifica las reglas de la sección 2, que el núcleo no mencione el giro
                                y que no haya paquetes con licencia GPL
    Integracion/                contra MySQL desechable; incluye las de migración
database/
  migrations/{modulo}/          guiones SQL numerados por módulo
src/frontend/                   desde IT-002 (Angular 22.3; guía en src/frontend/LEEME.md)
  aplicacion/src/app/           cascarón (marco visual) y muestra del Design System, solo en desarrollo
  bibliotecas/
    ui/                         Design System: tokens (fuente de valores), componentes base; no importa negocio ni nucleo
    nucleo/                     servicios comunes (tema)
    terceros/ … taller/         previsto: una biblioteca de carga diferida por módulo
  herramientas/                 pruebas de contraste, licencias, valores sueltos, frontera de ui y palabras del giro
```

La biblioteca `ui` implementa `diseno-interfaz.md` (DEC-065, SC-003): ningún módulo define estilos propios fuera de ella, salvo la distribución de su pantalla, y `ui` no importa nada de negocio.

Acceso a datos (ADR-014, DEC-066): Entity Framework Core 10 con el proveedor `Microting.EntityFrameworkCore.MySql`, solo en la capa de infraestructura de cada módulo; un contexto de datos por módulo con sus propias tablas; una conexión y una transacción compartidas por petición.

Rutas (DEC-067): rutas mínimas de ASP.NET Core, agrupadas por módulo bajo `/api/v1/{modulo}`; cada ruta se declara una sola vez, con su permiso. No se usan controladores.

Desde IT-004:
- **Rutas:** cada ruta lleva su acceso como metadato (`.ConPermiso("…")` o `.SinSesion()`). El permiso debe estar en `ModuloDeclaracion.Permisos`, y el arranque falla si falta el metadato.
- **Operación de base:** `Compartido/Datos/IConexionOperacion` abre una conexión y una transacción por operación con la cadena normalizada. Los contextos de cada módulo se montan sobre esa conexión y se unen a la transacción mediante un interceptor (hoy `Core.Infraestructura/Datos/InterceptorDeOperacion`; se extraerá a un ensamblado compartido cuando otro módulo tenga contexto propio). Escribir fuera de una operación se rechaza. Una operación no se usa desde tareas paralelas.
- **Módulos del producto:** `ModulosDeSucursal.DelProducto` lista los que se migran siempre; `Todos`, los que el anfitrión carga.

Las pruebas de arquitectura descubren solas los proyectos bajo `Modulos/`: un módulo nuevo queda vigilado sin registrarlo en ninguna lista, y su nombre debe seguir la forma `Plataforma.{Modulo}.{Capa}`.

El menú y las rutas de la aplicación web se arman con los módulos habilitados y los permisos del usuario.
