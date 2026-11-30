# SPEC-INV-002 — Conteos, ajustes, traspasos y resurtido

| | |
|---|---|
| Módulo | INV |
| Entrega | E1 (traspaso entre sucursales en V1) |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-INV-001, SPEC-CORE-002 |
| Decisiones | ADR-006 |

## 1. Objetivo

Mantener el inventario del sistema igual al físico y mover mercancía con control.

## 2. Alcance

Incluye: Conteo físico ciego; ajustes y mermas con autorización; traspasos entre almacenes de la sucursal; mínimos, máximos y punto de reorden; alerta y sugerencia de resurtido; productos sin movimiento.

No incluye: Traspasos entre sucursales y existencia en red (V1); pronóstico por demanda (futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-INV-008 a 010, 013, 015; FR-COM-009 |
| Reglas | BR-INV-001, 005, 007 |
| Historias | US-INV-007 a 010 |
| Casos de uso | UC-INV-04, 05 |
| Criterios de aceptación | AC-INV-01, 07, 08; CP-INV-53 |

## 4. Entidades y modelo de datos

`inv_conteo`, `inv_conteo_linea`, `inv_ajuste`, `inv_ajuste_linea`, `inv_traspaso`, `inv_traspaso_linea`, `inv_producto_almacen`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Conteos | `POST /inv/conteos`; `POST /{id}/capturar`, `/cerrar`, `/autorizar`; `GET` | `inv.conteo.ejecutar`, `inv.ajuste.autorizar` |
| Ajustes y mermas | `POST /inv/ajustes`; `POST /{id}/autorizar`; `GET` | `inv.ajuste.solicitar`, `inv.ajuste.autorizar` |
| Traspasos | `POST /inv/traspasos`; `POST /{id}/autorizar`, `/enviar`, `/recibir`, `/cerrar`; `GET` | `inv.traspaso.solicitar`, `.autorizar`, `.recibir` |
| Mínimos y máximos | `GET`, `PUT /inv/productos-almacen` | `inv.movimiento.registrar` |
| Resurtido y rotación | `GET /inv/resurtido`; `GET /inv/sin-movimiento?dias=` | `inv.existencia.consultar` |

## 6. Flujos

1. Conteo: al abrir se toma una foto de la existencia por producto; la captura es ciega; al cerrar se calcula la diferencia contra la foto ajustada por los movimientos ocurridos durante el conteo; la autorización genera los ajustes con folio.
2. Ajuste o merma: solicitud con motivo; autorización; movimiento con origen en el ajuste.
3. Traspaso: estados de `03-business-processes/procesos-inventario.md` §4. Enviar genera la salida en el origen y suma en tránsito en el destino; recibir genera la entrada y resta del tránsito.
4. Resurtido: para cada producto con disponible menor o igual al punto de reorden, cantidad sugerida = máximo − disponible − en tránsito. INV no consulta a compras (COM depende de INV, no al revés): cuando COM está habilitado, es COM quien toma esta lista, descuenta lo pendiente de recibir y presenta la sugerencia de compra (FR-COM-009).

## 7. Validaciones

- Quien cuenta no autoriza sus diferencias.
- Un producto no puede estar en dos conteos abiertos del mismo almacén.
- Ajuste con motivo del catálogo.
- Traspaso: origen y destino distintos; cantidad enviada no mayor al disponible; recibido acumulado no mayor al enviado.

## 8. Excepciones y recuperación

- Movimientos durante el conteo: se informan y se descuentan del cálculo.
- Recepción de traspaso con faltante o daño: la diferencia queda registrada; el traspaso se cierra con diferencia y genera un ajuste por autorizar.
- Conteo abandonado: se cancela sin efecto.

## 9. Seguridad

Autorizaciones de ajuste con límite por rol (cantidad o valor). Todo ajuste queda en bitácora con su autorización.

## 10. Pruebas

Integración: conteo con diferencia positiva y negativa; conteo con movimientos intermedios; segregación de funciones; traspaso completo, parcial y con diferencia; en tránsito no disponible; sugerencia de resurtido. Aceptación: AC-INV-01, 07, 08.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Conteo`, `ConteoLinea`, `Ajuste`, `AjusteLinea`, `Traspaso` (con máquina de estados), `TraspasoLinea`, `ProductoAlmacen` |
| Casos de uso | `AbrirConteo`, `CapturarConteo`, `CerrarConteo`, `AutorizarConteo`, `SolicitarAjuste`, `AutorizarAjuste`, `SolicitarTraspaso`, `AutorizarTraspaso`, `EnviarTraspaso`, `RecibirTraspaso`, `CerrarTraspaso`, `SugerirResurtido` |
| Contratos usados | Los de SPEC-INV-001 §5 y `Core.Contratos.IAutorizaciones` |
| Controladores | `ConteosController`, `AjustesController`, `TraspasosController`, `ResurtidoController` |
| Migraciones | Las siete tablas; series de folios; permisos |
| Interfaz | Captura de conteo apta para tableta; comparación y autorización; solicitud de ajuste; seguimiento de traspasos; lista de resurtido |
| Orden | 1) ajustes; 2) conteo; 3) mínimos y máximos; 4) resurtido; 5) traspasos |

## 12. Preguntas abiertas

1. Tolerancia de conteo y límites de autorización de ajustes.
2. ¿Hay más de un almacén por sucursal en el cliente de validación? Si no, el traspaso puede esperar a V1.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
