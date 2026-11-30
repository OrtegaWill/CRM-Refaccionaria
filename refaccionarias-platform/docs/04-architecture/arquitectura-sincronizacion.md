# Arquitectura de sincronización

Fase 3 — 2026-11-29 — Estado: línea base (DEC-056); DEC-004 confirmado; ADR-009 aceptado (DEC-059). Se construye en V1; lo marcado "desde E1" se incluye en la primera entrega para no migrar datos después.

## 1. Principios (de las fuentes)

1. Se sincronizan **hechos**, no tablas (BR-SYN-007).
2. Cada dato tiene un dueño; solo el dueño lo modifica (BR-SYN-005).
3. Recibir dos veces lo mismo no lo duplica (BR-SYN-004).
4. La sucursal nunca espera al central para operar.

## 2. Dueño de cada dato

| Dato | Dueño | Dirección | Mecanismo |
|---|---|---|---|
| Ventas, pagos, cortes, movimientos de inventario, compras, órdenes de servicio, comprobantes fiscales | La sucursal que los generó | Sucursal → central | Eventos |
| Catálogo comercial, listas de precios, reglas de descuento | Central (empresa) | Central → sucursales | Versión completa |
| Catálogo automotriz de referencia | Central (plataforma) | Central → sucursales | Versión completa |
| Parámetros de empresa, roles, usuarios | Central | Central → sucursales | Versión completa |
| Parámetros de sucursal, terminales | La sucursal | Sucursal → central | Eventos (informativo) |
| Terceros | Empresa, con alta permitida en la sucursal | Ambas | Eventos, con detección de duplicados en el central |
| Saldo de crédito del cliente | Central (consolida) | Sucursal → central → sucursales | Eventos de cargo y abono; saldo consolidado de regreso |
| Traspaso entre sucursales | Compartido por etapa: el origen es dueño del envío; el destino, de la recepción | Sucursal ↔ central ↔ sucursal | Eventos |
| Existencia de otras sucursales | Cada sucursal | Sucursal → central → sucursales | Resumen periódico, con fecha |

Con una sola sucursal (E1, E2) la sucursal es dueña de todo. Al activar el central, la propiedad de los datos de empresa pasa a él en un procedimiento de alta único (FR-SYN-011).

## 3. Bandeja de salida (desde E1)

```mermaid
sequenceDiagram
    participant U as Caso de uso
    participant DB as Base local
    participant D as Despachador (tarea en segundo plano)
    participant C as Central
    U->>DB: Transacción: datos de negocio + evento en bandeja de salida
    Note over U,DB: O se guardan ambos o ninguno
    D->>DB: Lee eventos pendientes, en orden
    D->>C: Envía lote
    C->>C: Bandeja de entrada: descarta los ya recibidos, aplica los nuevos
    C-->>D: Confirmación por evento
    D->>DB: Marca enviados
```

Contenido de un evento: identificador global, tipo, versión del tipo, organización, empresa, sucursal, terminal, usuario, fecha y hora local, número de secuencia de la sucursal, y el cuerpo con los datos del hecho.

En E1 el despachador está apagado y los eventos se acumulan. Para que la bandeja no crezca sin fin en instalaciones que nunca activen el central, un parámetro permite purgar eventos con más de N días.

## 4. Bandeja de entrada e idempotencia

Quien recibe guarda el identificador de cada evento aplicado. Un evento repetido se confirma sin volver a aplicarse. Un evento que no puede aplicarse (referencia a un dato que aún no llega, versión no soportada) va a una **cola de revisión** con su motivo; los eventos posteriores que no dependen de él siguen su curso. Un evento que depende de otro aún no recibido se reintenta antes de ir a revisión.

## 5. Orden

- Dentro de una sucursal, los eventos llevan número de secuencia. El central los aplica en ese orden por sucursal.
- Entre sucursales no hay orden global, ni se necesita: cada operación pertenece a una sola sucursal.
- Los traspasos entre sucursales se correlacionan por el identificador global del traspaso.

## 6. Distribución del central a la sucursal

Catálogos y configuración viajan como **versiones completas**: la sucursal descarga, valida y activa en un solo paso; si algo falla, sigue la versión anterior (BR-CORE-009). La sucursal pregunta periódicamente si hay versión nueva; el central no abre conexiones hacia la sucursal.

Para volúmenes grandes (catálogo automotriz) la versión se transmite como diferencias respecto de la anterior, pero se activa completa.

## 7. Conflictos

Con dueño único, la mayoría de los conflictos no existen. Los que quedan:

| Conflicto | Resolución | Estado |
|---|---|---|
| El mismo cliente creado en dos sucursales sin conexión | El central acepta ambos y marca posible duplicado; una persona fusiona (FR-TER-008) | PROPUESTO |
| Cliente editado en la sucursal y en el central | Gana el central para condiciones comerciales y crédito; para datos de contacto, la edición más reciente; ambas quedan en bitácora | PROPUESTO; requiere validación |
| Venta a crédito que excede el límite por saldo desactualizado | Se acepta; el central la reporta como excedida | PROPUESTO; requiere decisión del negocio |
| Venta de un producto que el central ya desactivó | Se acepta: la venta ocurrió | PROPUESTO |
| Traspaso recibido con diferencia | Registrado por el destino; el origen lo ve como diferencia por resolver | CONFIRMADO [D-01 §7.6] |

Toda resolución manual queda en bitácora (CAP-142).

## 8. Versiones de esquema

Cada tipo de evento tiene versión. El central acepta la versión actual y la anterior. Una sucursal demasiado atrasada deja de sincronizar hasta actualizarse, y sigue operando localmente; el monitoreo la marca (FR-SYN-012).

## 9. Monitoreo

Por sucursal: última conexión, versión de la aplicación, eventos pendientes de enviar, eventos en revisión, versión de catálogo y de configuración activa. Tres estados distinguibles: sin conexión, atrasada y con error (CAP-144). Todo dato consolidado muestra la fecha de la última sincronización de su sucursal (NFR-SIN-03).

## 10. Comprobantes fiscales

El timbrado lo hace la sucursal directamente con el PAC; no pasa por el central. El evento "comprobante timbrado" viaja al central para consolidar. Así la facturación no depende de la sincronización (BR-FIS-004).

## 11. Lo que se incluye desde E1

| Elemento | Motivo |
|---|---|
| Identificador global como llave de toda operación | Evita reasignar llaves al consolidar |
| Columnas de organización, empresa y sucursal | Evita migrar al llegar la segunda sucursal |
| Terminal y usuario en cada operación | Trazabilidad |
| Evento en la bandeja de salida por cada operación sincronizable | Permite activar el central sin reconstruir historia |
| Versión en cada registro | Detección de conflictos |

## 12. Lo que queda abierto

- Hospedaje del nivel central y su costo de operación.
- Reglas de crédito sin conexión (sección 7).
- Si las fotografías del taller se envían al central siempre o bajo demanda; la propuesta es bajo demanda.
