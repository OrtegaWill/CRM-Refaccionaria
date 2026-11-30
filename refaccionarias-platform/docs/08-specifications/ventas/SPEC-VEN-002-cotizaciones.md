# SPEC-VEN-002 — Cotizaciones

| | |
|---|---|
| Módulo | VEN |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-VEN-001 |
| Decisiones | Supuesto DEC-047 |

## 1. Objetivo

Dar al cliente un precio firme por un plazo y convertirlo en venta sin recapturar.

## 2. Alcance

Incluye: Cotización con folio y vigencia; impresión y envío; estados; vencimiento automático; conversión total o parcial a venta; cierre como perdida con motivo.

No incluye: Conversión a pedido y cotización por mensajería (V1 y futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-001 a 003 |
| Reglas | BR-VEN-001, 002; BR-CAT-002; BR-AUT-008; BR-INV-010 |
| Historias | US-VEN-007, 008 |
| Casos de uso | UC-VEN-02 |
| Criterios de aceptación | AC-VEN-06; AC-CAT-01; CP-VEN-51 |

## 4. Entidades y modelo de datos

`ven_cotizacion`, `ven_cotizacion_linea` (mismas columnas de precio y descuento que la línea de venta, más `cantidad_convertida`). Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Cotizaciones | `POST`, `GET`, `PUT /ven/cotizaciones` | `ven.cotizacion.crear` |
| Convertir | `POST /ven/cotizaciones/{id}/convertir` (líneas y cantidades) | `ven.venta.crear` |
| Perder | `POST /ven/cotizaciones/{id}/perder` (motivo) | `ven.cotizacion.crear` |
| Imprimir | `GET /ven/cotizaciones/{id}/pdf` | `ven.cotizacion.crear` |

## 6. Flujos

1. Crear: usa el mismo cálculo de precios que la venta; asigna folio; vigencia = fecha + parámetro; guarda copia de precios.
2. Convertir: prepara una venta con las líneas y los precios de la cotización, marcada con origen en la cotización; la confirmación sigue SPEC-VEN-001, con la diferencia de que el precio no se recalcula mientras la cotización esté vigente.
3. Vencimiento: tarea diaria que pasa a vencida las abiertas fuera de vigencia y publica el evento.
4. La cotización no reserva existencia.

## 7. Validaciones

- Cliente identificado o prospecto; no se cotiza al público en general salvo parámetro.
- Vigente para convertir.
- Cantidad a convertir no mayor a la cotizada menos la ya convertida.
- Con vehículo en contexto, la cotización lo registra.

## 8. Excepciones y recuperación

- Sin existencia al convertir: manejo de faltantes de la venta.
- Excepción de precio en la cotización: se autoriza al cotizar y la autorización viaja a la venta.
- Cotización vencida: se duplica como nueva con precios actuales.

## 9. Seguridad

Un vendedor ve sus cotizaciones; el supervisor, todas las de la sucursal.

## 10. Pruebas

Integración: conversión total y parcial; precio firme tras cambio de lista; vencimiento; pérdida con motivo obligatorio. Aceptación: AC-VEN-06, AC-CAT-01.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Cotizacion`, `CotizacionLinea` |
| Casos de uso | `CrearCotizacion`, `EditarCotizacion`, `ConvertirCotizacion`, `PerderCotizacion`, `VencerCotizaciones` |
| Controladores | `CotizacionesController` |
| Eventos | `ven.cotizacion.creada`, `.convertida`, `.vencida`, `.perdida` |
| Migraciones | Dos tablas; serie; parámetro de vigencia; motivos de pérdida |
| Interfaz | Reutiliza la pantalla de venta en modo cotización; lista de cotizaciones; impresión |
| Orden | 1) cotización sobre la calculadora; 2) impresión; 3) conversión; 4) vencimiento; 5) pérdida |

## 12. Preguntas abiertas

1. Vigencia por defecto.
2. ¿La cotización es M o S en E1? (`07-backlog/prioridades.md` §6).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
