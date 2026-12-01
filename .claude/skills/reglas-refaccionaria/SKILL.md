---
name: reglas-refaccionaria
description: Reglas de negocio duras de la plataforma ERP + CRM en su escenario de refaccionaria (Juquilita). Usar cuando se programe o revise POS, inventario, descuentos, precios, folios, traspasos, clientes, usuarios o multi-sucursal. Contiene RN-01 a RN-28, descuentos no acumulables, inventario append-only y la regla EmpresaId/SucursalId. No usar para CFDI detallado (ver cfdi-40) ni para catálogo y compatibilidad (ver catalogo-partes).
---

# Reglas de refaccionaria — lo que nunca se puede romper

> **Vigencia (30 nov 2026).** Esta guía resume reglas de las fuentes
> originales y se conserva como apoyo y lista de revisión. La fuente de
> verdad es el expediente (`refaccionarias-platform/docs/`): si algo
> aquí lo contradice, vale el expediente y se avisa al coordinador.
> - Reglas: cada RN tiene su regla BR equivalente en
>   `02-requirements/reglas-negocio.md` (tabla final RN → BR). En
>   pruebas y mensajes de error se usa el identificador BR.
> - Módulos: los M-nn son nombres antiguos. M-10 = VEN y POS; M-11 = INV, COM y TER; M-17 = CORE, CAT y REP; M-18 = TER, CORE, FIN y AUT; M-19 a M-21 = TAL. Tabla completa en `01-discovery/propuesta-modularizacion.md` §5.
> - Datos: los nombres de entidad de esta guía (`EmpresaId`,
>   `VentaLinea`…) son los de las fuentes. Los vigentes van en
>   minúsculas con guion bajo y prefijo de módulo: ver
>   `05-data-model/modelo-fisico.md` y `catalogo-tablas.md`.
> - Motor de base de datos: MySQL 8.
> - Frontera: las reglas de compatibilidad, vehículo y parte OEM son de AUT; las fiscales, de FIS. No se programan dentro de los módulos generales.
> - Sentido de las dependencias: POS → VEN, COM → INV, TAL → VEN e INV. El taller ya no está fuera del alcance: es la segunda entrega.

Fuente: FRD Nexus Autoparts v1.0 (RN-01–RN-28), funcionalidad mínima v2.2, especificación `02-reglas-transversales.md` y `01-modelo-datos.md`.
Stack: Angular + ASP.NET Core + MySQL 8 por sucursal. Primera entrega (E1) = 1 empresa, 1 sucursal (Juquilita), pero el modelo es multi-empresa y multi-sucursal desde el día 1.
Si una regla de esta skill contradice una intuición o un ejemplo de otro sistema, manda esta skill. Si contradice el FRD, avisar al coordinador y no decidir solo.

## 1. Regla de oro multi-empresa / multi-sucursal

- Jerarquía: Organización → Empresa (razón social) → Sucursal → todo lo demás (DEC-040). Juquilita es la Empresa 1.
- `EmpresaId` y `SucursalId` en TODAS las tablas de operación: ventas, detalle de venta, movimientos de inventario, compras, traspasos, cortes de caja, órdenes de taller, clientes, proveedores, usuarios, folios y CFDI. También en maestras por empresa/sucursal: listas de precios, parámetros, series de folios, cajas, dispositivos y almacenes.
- Ninguna consulta de operación sin filtro por `EmpresaId` y `SucursalId`.
- El token del usuario lleva `EmpresaId` y `SucursalId`; el API toma la sucursal del token, no de lo que manda el front.
- Cada operación nace con GUID global único, con empresa, sucursal, servidor, terminal, fecha/hora local y versión del esquema.
- Folios consecutivos por sucursal y serie, sin colisiones entre sucursales. Folio humano, folio provisional offline y UUID global son tres cosas distintas.
- Qué es global / por empresa / por sucursal: global = catálogo OEM/TecDoc, marcas, modelos, años; por empresa = catálogo comercial, precios, clientes, proveedores, razón social para CFDI; por sucursal = stock, ventas, cajas, parámetros, folios.

## 2. Terminales autorizadas

- Separar quién entra y desde qué equipo entra. Un usuario válido desde una terminal no autorizada no puede vender.
- Cada petición lleva JWT del usuario + token del dispositivo en un header; sin token de dispositivo, el API responde 403.
- Validar en cada petición: dispositivo existe y está Activo (no Bloqueado ni Pendiente), pertenece a esa `EmpresaId`/`SucursalId`, el usuario también pertenece a esa empresa/sucursal, y el tipo de terminal tiene permiso para ese módulo (una tableta de bodega no abre el POS).
- Registrar en cada venta, movimiento y corte: `UsuarioId` y `DispositivoId`.
- Enrolamiento: código de un solo uso de 8 dígitos, expira en 15 minutos. Robo/pérdida: bloquear en el portal; en VPS el bloqueo es inmediato, en local al sincronizar.

## 3. RN-01 a RN-28 — resumen operativo

- RN-01 Compatibilidad solo por tabla de aplicaciones marca-modelo-año-motor; nunca por similitud de nombre.
- RN-02 Motor obligatorio antes de listar partes dependientes de versión. No rellenar con partes de otro motor.
- RN-03 Números de parte normalizados: mayúsculas, sin guiones, espacios ni ceros decorativos definidos por marca. `DDNC-9911`, `ddnc 9911` y `DDNC9911` son la misma búsqueda.
- RN-04 Referencia cruzada bidireccional para búsqueda; sustitución direccional (A sustituye a B sin que B sustituya a A).
- RN-05 Sin existencia en red, la ficha no promete precio ni entrega; deriva a cotización.
- RN-06 La existencia pública no aparta; el apartado nace en cotización aceptada o venta, con vigencia.
- RN-07 Toda cotización lleva folio, vehículo, vigencia y precio firme dentro de su ventana.
- RN-08 Cotización aceptada se convierte en venta sin recapturar y conserva líneas y precios.
- RN-09 Pieza usada es ejemplar único: una venta la agota en todos los canales. (Posterior, no MVP.)
- RN-10 Grado de condición y vehículo donador quedan impresos en la venta de usados. (Posterior.)
- RN-11 Ninguna venta cobra líneas con faltante sin decidir: parcial, traspaso o faltante con anticipo.
- RN-12 Descuento o precio fuera de política exige autorización con registro de autorizador.
- RN-13 Inventario append-only: errores se compensan con movimiento contrario referenciado. Nunca editar ni borrar un movimiento.
- RN-14 Existencia es saldo calculado por parte-sucursal-bodega, nunca un campo editable.
- RN-15 Diferencias de toma física solo con autorización y folio.
- RN-16 Venta en negativo prohibida por defecto; excepción con permiso expreso y registro.
- RN-17 Sin datos fiscales válidos CFDI 4.0 no hay factura individual; la venta va a factura global del período. La venta no se bloquea.
- RN-18 Un folio de venta se factura una sola vez; devolución facturada genera nota de crédito relacionada.
- RN-19 Una sola fuente de existencia para mostrador, web, WhatsApp y Mercado Libre.
- RN-20 Orden de Mercado Libre se surte solo como venta del POS, con origen marketplace. (Posterior.)
- RN-21 El agente de IA no cotiza precio cerrado sin aplicación confirmada; escala a humano ante ambigüedad. (Posterior.)
- RN-22 Toda cotización del agente es cotización del sistema: mismo folio, vigencia e inventario. (Posterior.)
- RN-23 Venta offline usa folio provisional reconciliable; prohibido duplicar folio o timbrado al sincronizar.
- RN-24 Actualización de catálogo por versión completa: una versión parcial nunca queda activa.
- RN-25 Cambios de precio aplican a ventas nuevas; cotizaciones vigentes y ventas históricas no cambian.
- RN-26 Precios por sucursal permitidos dentro de política de empresa; cada venta guarda el precio aplicado.
- RN-27 Cliente de flotilla compra contra límite de crédito y registra vehículo por consumo. (Posterior en su forma completa.)
- RN-28 Acciones sensibles (cancelar, ajustar, autorizar) exigen rol y quedan en bitácora con usuario y hora.

## 4. Descuentos — regla completa (decidido 2026-11-25)

- Terceros (TER; antes M-18) asigna % de descuento por cliente, con vigencia y tope máximo (`descuento_porcentaje`, `descuento_vigencia_desde/hasta`, `descuento_tope`).
- Ventas (VEN; antes M-10) aplica en automático ese % sobre el precio de lista por tipo de cliente.
- NO acumulables: por línea solo 1 descuento. Evaluar los aplicables (por cliente, por producto, por categoría, por volumen, promoción vigente, manual) y aplicar solo el mayor porcentaje. Nunca se suman.
- Bloquear un segundo descuento en la misma línea una vez aplicado el primero.
- Descuento manual dentro del límite del rol; excederlo pide autorización registrada.
- Si el precio resultante queda por debajo del margen mínimo, pedir autorización registrada.
- Registrar en cada línea (`VentaLinea`): `tipo_descuento`, `descuento_porcentaje`, `descuento_monto` y `autorizo_id` cuando aplique. Registrar precio distinto al de lista con motivo y autorizador.
- Descuento fuera de vigencia no se aplica. Descuento con tope alcanzado no se aplica por encima del tope.
- Por definir (NO inventar): % concretos por tipo de cliente, margen mínimo concreto. Pedirlos al coordinador / Ortega antes de programar el cálculo.

## 5. Precios

- Listas por tipo de cliente: mostrador, taller, flotilla, mayoreo. Precios en MXN, con IVA incluido o desglosado según configuración de la empresa, consistente en cotización, venta y factura.
- Un cambio de precio aplica a ventas nuevas; cotizaciones vigentes conservan su precio hasta vencer; ventas históricas no cambian (RN-25).
- Cada venta guarda snapshot: nombre, número y precio aplicado al momento de venderse. Ningún cambio de catálogo maestro afecta ventas históricas.
- Redondeo a dos decimales en línea y total reconciliable con el CFDI.

## 6. Inventario y traspasos

- Movimientos: entrada por compra, entrada por traspaso, entrada por devolución, salida por venta, salida por traspaso, salida por merma, ajuste por toma física, apartado y liberación de apartado.
- Todo movimiento nace de un documento; no hay movimientos huérfanos. El apartado NO es salida: es reserva sobre el saldo, con expiración.
- Existencia = suma de movimientos por parte-bodega. `SaldoInventario` es caché derivado (`existencia`, `apartado`, `disponible = existencia - apartado`); si difiere de la suma, dispara reconciliación, no edición manual.
- Costo: registrar costo promedio o último costo por empresa; el cambio de costo no revalúa ventas pasadas. Método de costeo (promedio ponderado o FIFO) — Por definir, no inventar.
- Toma física ciega por zona; diferencias solo con autorización y folio (RN-15).
- Bodega central (decidido 2026-11-25/26, posterior al MVP en su forma multi-sucursal): las compras entran a la bodega central; las sucursales reciben stock solo por traspaso; el POS vende solo del stock local de su sucursal; también hay traspasos entre sucursales.
- Estados de traspaso: solicitado, autorizado, preparado, en tránsito, recibido parcial o total, cerrado. Mercancía en tránsito NO disponible en destino hasta su recepción. Salida en origen y entrada en destino ligadas al mismo traspaso.

## 7. POS, caja y devoluciones

- Validar existencia antes de cobrar. Faltante: decidir parcial, traspaso o anticipo antes de cobrar (RN-11).
- Cobro en efectivo, tarjeta o mixto (varios `Pago` por venta). Un pago electrónico no se considera aprobado solo porque se haya iniciado la solicitud.
- En la venta de mostrador, el inventario sale al confirmar la venta con su pago, en una sola transacción y en el almacén correcto. En el taller no: la salida ocurre al entregar la pieza al técnico y el cobro no mueve inventario (BR-TAL-006 a BR-TAL-010).
- Devolución por folio de venta, con regreso a inventario cuando aplique. Las ventas confirmadas no se borran físicamente.
- Corte de caja por usuario y turno, con diferencias registradas. Reapertura de turno solo con autorización y auditoría.
- Mano de obra en taller (módulo TAL, entrega E2): por servicio de catálogo con precio de catálogo por defecto, o libre con descripción, cantidad, mecánico, tiempo y precio al momento. Si el precio manual queda por debajo del precio de catálogo o del precio mínimo del servicio (catálogo comercial, CAT), pedir autorización registrada con motivo y autorizador. Mismo servicio dos veces = dos líneas separadas.

## 8. Seguridad y bitácora

- Roles: configurables, con una semilla de trece (`02-requirements/permisos.md`); cajero, vendedor, almacenista y administrador están entre ellos. Permisos por acción sensible: descuento, precio, cancelación, ajuste de inventario.
- Acciones sensibles exigen rol y quedan en bitácora (`Auditoria`) con usuario, fecha, entidad, acción y valores anterior/nuevo (RN-28).
- Contraseñas con hash seguro, nunca texto plano. HTTPS para comunicaciones remotas. Secretos fuera del código. No commitear secretos ni datos fiscales reales.

## 9. Checklist para el revisor

Antes de dar por buena una iteración, verificar pasa/falla:
1. ¿Toda consulta de operación filtra por `EmpresaId` y `SucursalId`?
2. ¿La existencia se calcula por movimientos y no se edita como campo?
3. ¿El descuento aplica solo el mayor, uno por línea, y registra tipo/porcentaje/monto/autorizador?
4. ¿La venta en negativo está bloqueada salvo permiso expreso registrado?
5. ¿El folio es consecutivo por sucursal y serie, sin duplicados, y el offline es provisional reconciliable?
6. ¿Toda acción sensible queda en bitácora con usuario y hora?
7. ¿La venta guarda snapshot de nombre, número y precio?

Si algo de esta lista falla, devolver la lista exacta de fallos al programador. El revisor no corrige código.

## Clasificación de tareas: simple o compleja (DEC-104, regla fija)

1. **Clasificación.**
   - **Simple:** CRUD directo a una sola tabla, sin reglas de negocio, sin cálculos, sin transacciones de varias tablas y sin tocar dinero, inventario, crédito, autorizaciones, CFDI ni sincronización. Ejemplos: altas, bajas, cambios y listados de catálogos; cambios de textos o de la interfaz; datos semilla y configuración.
   - **Compleja:** todo lo que tenga reglas de negocio, cálculos, dinero, inventario, descuentos, crédito, autorizaciones, CFDI o timbrado, traspasos, compras, taller, sincronización, concurrencia o transacciones de varias tablas.
   - **Ante cualquier duda, es compleja.**
   - El coordinador clasifica cada iteración en su ficha.
2. **Pruebas .NET.**
   - **Simple:** no se hacen pruebas de integración .NET. Solo se verifica que compila y que el endpoint responde.
   - **Compleja:** las pruebas de integración .NET son obligatorias, con un **tope de 10 minutos por corrida**. Si una corrida pasa de 10 minutos se aborta, se reporta y no se deja corriendo. Se reutiliza **un solo contenedor MySQL por corrida** y se limpia al terminar.
3. **Revisión y aprobación.**
   - **Simple:** programador → el coordinador aprueba en automático y fusiona, con las verificaciones de CI en verde. No se lanzan revisor ni aprobador.
   - **Compleja:** programador → revisor → aprobador → el coordinador fusiona.

Motivo: evitar otra saturación como la de IT-015, cuya corrida de pruebas pasó más de un día al 151 % de CPU. Esta regla prevalece sobre DEC-098 (E) y ajusta DEC-103 (el tope de la batería del servidor baja a 10 minutos).

## Optimización de revisiones, pruebas y tokens (DEC-105, regla fija)

Ajusta DEC-098 y DEC-104. Si se contradicen, vale esta.

1. **El aprobador entra solo al cierre de cada ola o módulo.** Revisa en conjunto todo lo integrado de la ola, con una sola demo contra el servidor real. No interviene por iteración.
2. **El revisor trabaja acotado.**
   - Solo lee el diff, la ficha IT-nnn y los archivos tocados.
   - Corre solo `dotnet test --filter` del módulo afectado, o las pruebas del frontend de los archivos tocados.
   - No hace sondas ni demos.
   - Hace como máximo 3 mutaciones dirigidas.
   - Su reporte tiene 20 líneas como máximo: PASA o FALLA, con `archivo:línea`.
   - **Hay como máximo 2 ciclos.** Al segundo fallo, escala al coordinador y no hay un tercero.
3. **Pruebas acotadas.**
   - Solo en tareas complejas, con un tope de 10 minutos.
   - **Una sola corrida de integración .NET a la vez en todo el servidor**, con el candado `flock /tmp/claude-0/pruebas.lock`.
   - **Un MySQL reutilizable compartido:** el contenedor `plataforma-mysql-pruebas` lo levanta el coordinador. Cada corrida usa una base propia y la borra al terminar. Se baja al cerrar la ola.
   - **La batería completa la corre solo la CI de GitHub.** En local, solo lo filtrado.
   - Mutaciones: el programador hace una por criterio y el revisor, como máximo 3.
4. **Modelos.**
   - **Haiku** para checklists, revisión de tareas simples y pasadas cortas.
   - **Sonnet** para la primera revisión de una tarea compleja.
   - **Opus** para el aprobador y el coordinador.
5. **Simple:** el coordinador aprueba y fusiona, sin revisor ni aprobador. **Compleja:** revisor por iteración y aprobador al cierre de la ola.
6. **Tokens.**
   - **Encargos cortos,** que remiten a la ficha y a secciones exactas sin copiar el contexto.
   - **Reportes de 40 líneas como máximo** para programadores y de 20 para revisores.
   - **Los agentes se continúan con SendMessage** en lugar de relanzarlos.
   - **Fichas breves:** alcance, criterios y reserva.
   - **Un checkpoint por cambio de estado real,** agrupado.
   - **Respuestas cortas a Ortega:** una tabla de estado y solo las decisiones que le tocan.
7. **Integración por lote.** Las iteraciones de una ola se integran juntas cuando es posible, y la CI corre una vez por lote.

## Revisión por paquete (DEC-107, regla fija)

1. **Las iteraciones independientes se revisan en paquete.** Son las que no comparten archivos ni dependen una de otra; por ejemplo, el servidor de un programador y la interfaz del otro.
2. **Las iteraciones encadenadas se revisan solas y de inmediato.** Si B se construye encima de A, A se revisa en cuanto se entrega: en modo acotado y con Haiku cuando se pueda.
3. **Tope de encadenamiento:** un programador tiene como máximo **una** iteración sin revisar debajo de la que programa. Antes de empezar una tercera encima, se revisa la de abajo.
4. **Cierre del paquete:** con 2 iteraciones independientes listas, o cuando una lleve 12 horas esperando, lo que ocurra primero.
5. **Una sola pasada para el paquete:**
   - una copia;
   - el MySQL compartido;
   - una corrida filtrada por la unión de los módulos tocados.
6. **Un veredicto por iteración.** La que falla regresa a su programador; las demás siguen hacia la integración.
7. **Se mantiene** el máximo de 2 ciclos por iteración, y al segundo fallo se escala al coordinador.
8. **La CI de GitHub corre en cada pull request al momento.** El aprobador entra una vez por ola (DEC-105).
