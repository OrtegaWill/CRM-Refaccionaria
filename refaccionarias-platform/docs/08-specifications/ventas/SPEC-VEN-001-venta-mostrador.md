# SPEC-VEN-001 — Precio, descuento y venta de mostrador

| | |
|---|---|
| Módulo | VEN (usa INV y FIN por contrato; POS la orquesta para el cobro) |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-CAT-001, SPEC-TER-001, SPEC-INV-001, SPEC-CORE-002. Opcional: SPEC-FIN-001 (crédito). SPEC-POS-001 depende de esta, no al revés |
| Decisiones | ADR-005, ADR-011; DEC-008 (descuentos, confirmada) |

## 1. Objetivo

Confirmar una venta correcta de una sola vez: precio de la lista del cliente, un solo descuento (el mayor), existencia validada, pago registrado e inventario actualizado, todo o nada.

## 2. Alcance

Incluye: cálculo de precio, descuento e impuestos; reglas de descuento por cliente y manual; captura; manejo de faltantes; excepciones de precio con autorización; confirmación atómica; venta a crédito; copia de datos en el documento.

No incluye: cotizaciones (SPEC-VEN-002); cancelación, devolución, anticipos y documentos de otro origen (SPEC-VEN-003); descuentos por producto, categoría, volumen y promoción (V1: la tabla y el algoritmo ya los admiten).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-004 a 008, 016, 019; FR-POS-002, 003 |
| Reglas | BR-VEN-003 a 008; BR-CAT-002, 006, 007; BR-INV-009; BR-POS-001; BR-FIN-002 |
| Historias | US-VEN-001 a 006 |
| Casos de uso | UC-VEN-01, UC-VEN-03 |
| Criterios de aceptación | AC-VEN-01 a 05, 07; AC-INV-04, 05; AC-FIN-01; CP-VEN-50 |

## 4. Entidades

`ven_documento`, `ven_documento_linea`, `ven_regla_descuento`, `pos_venta_espera`. Diccionario de datos §8 y §9.

`ven_regla_descuento`: `tipo` (producto, categoría, volumen, promoción), `concepto_id` o `categoria_id`, `cantidad_minima`, `porcentaje`, `vigente_desde`, `vigente_hasta`, `activa`. El descuento por cliente vive en `ter_condicion_cliente`.

## 5. Algoritmo de precio y descuento

Para cada línea, con el cliente y la fecha de la operación:

1. **Precio de lista**: el precio vigente del concepto en la lista del cliente; si el cliente no tiene lista, la lista por defecto de la empresa.
2. **Candidatos de descuento**: por cliente (si está vigente y bajo su tope), por producto, por categoría, por volumen (si la cantidad alcanza el mínimo), por promoción vigente y el manual capturado.
3. **Elección**: el de mayor porcentaje. En empate, gana el primero en este orden: promoción, volumen, producto, categoría, cliente, manual. Se guarda su tipo.
4. **Límite del manual**: si el manual es el elegido y supera el límite del rol, requiere autorización.
5. **Margen**: si el precio resultante deja un margen menor al mínimo del concepto o de su categoría, requiere autorización. Margen = (precio sin impuesto − costo promedio) ÷ precio sin impuesto.
6. **Impuestos y redondeo**: según la configuración de la empresa (precio con impuesto incluido o desglosado); dos decimales por línea; el total es la suma de las líneas.

El orden de desempate del paso 3 y la fórmula del margen son PROPUESTOS: las fuentes no los definen. El tope del descuento por cliente se interpreta como porcentaje máximo; si el negocio lo entiende como monto acumulado, cambia el paso 2.

Este cálculo es un contrato (`ICalculoPrecios`) que también usan cotizaciones y el presupuesto del taller, para que el precio sea el mismo en todos los documentos.

## 6. API

| Operación | Ruta | Permiso |
|---|---|---|
| Calcular | `POST /ven/precios/calcular` | `ven.venta.crear` |
| Confirmar documento sin cobro inmediato (a crédito o pendiente de cobro) | `POST /ven/documentos` | `ven.venta.crear` |
| Confirmar venta de mostrador con cobro | `POST /pos/ventas` (ruta de POS; ver SPEC-POS-001) | `ven.venta.crear` y `pos.cobro.registrar` |
| Consultar | `GET /ven/documentos`, `/{id}` | `ven.venta.crear` o `rep.ventas.consultar` |
| Venta en espera | `POST`, `GET`, `DELETE /pos/ventas-espera` | `ven.venta.crear` |
| Reglas de descuento | `GET`, `POST`, `PUT /ven/reglas-descuento` | `cat.precio.administrar` |

Contrato de la confirmación en `04-architecture/catalogo-api.md` §5. **Dirección de la dependencia**: POS depende de VEN, nunca al revés (`04-architecture/arquitectura-modular.md` §3). Por eso la venta de mostrador con cobro la orquesta POS: abre la transacción, pide a VEN confirmar el documento por su contrato `IConfirmacionVentas`, registra los pagos en el turno y le informa a VEN el importe pagado por `IPagosDeDocumento`. VEN nunca llama a POS. La petición puede traer por línea la decisión de faltante: `"faltante": "vender_disponible" | "quitar" | "autorizar_negativo"`.

## 7. Flujo de la confirmación

```mermaid
sequenceDiagram
    participant C as Terminal
    participant P as POS (orquesta)
    participant V as VEN
    participant F as FIN (opcional)
    participant I as INV (opcional)
    C->>P: Confirmar venta con pagos (clave de idempotencia)
    P->>P: Valida turno abierto
    P->>V: Confirmar documento (contrato IConfirmacionVentas)
    V->>V: Recalcula precios y descuentos; compara con lo enviado
    alt Excepción sin autorización
        V-->>C: 428 requiere autorización
    end
    V->>F: ¿Crédito disponible? (si hay parte a crédito)
    V->>V: Asigna folio (bloquea la serie)
    loop Por cada línea de producto
        V->>I: Registrar salida (origen: línea de venta)
    end
    V->>F: Crear documento por cobrar (si hay parte a crédito)
    V->>V: Guarda documento y líneas con copia de datos; bitácora; evento
    V-->>P: Documento confirmado y saldo por pagar
    P->>P: Registra pagos en el turno
    P->>V: Informar pago aplicado (contrato IPagosDeDocumento)
    V->>V: Actualiza saldo por pagar; si llega a cero, evento de documento pagado
    P-->>C: 201 con folio, totales y cambio
    Note over C,I: Una sola transacción de base de datos, abierta por POS
```

Si cualquier paso falla, nada se guarda y el folio no se consume.

## 8. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Turno abierto del usuario en la caja de la terminal, cuando hay pagos (lo valida POS antes de llamar a VEN) | BR-POS-001 | 422 `BR-POS-001` |
| Cliente activo y no bloqueado | BR-TER-002 | 422 |
| Conceptos activos | BR-CAT-004 | 422 |
| El precio y el descuento enviados coinciden con el cálculo, o hay autorización válida para esa línea | BR-VEN-004 a 006 | 428 |
| Un solo descuento por línea | BR-VEN-004 | 422 |
| Existencia por línea, o decisión de faltante | BR-VEN-003 | 422 `BR-VEN-003` con las líneas |
| Pagos = total, salvo la parte a crédito | — | 422 |
| Crédito disponible y sin saldo vencido | BR-FIN-002 | 428 |
| Pago electrónico con referencia (lo valida POS) | BR-POS-002 | 422 `BR-POS-002` |

## 9. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Reintento por corte de red | Misma clave: se devuelve la venta registrada |
| Otra terminal tomó la última pieza | 422 `BR-VEN-003` solo para esa línea; la terminal ofrece las opciones de faltante |
| Cambió el precio de lista entre la captura y la confirmación | Rige el precio vigente al confirmar; la terminal muestra la diferencia y pide confirmar |
| Impresora sin responder | La venta está confirmada; se reimprime |
| INV o FIN deshabilitados | No se validan existencias ni crédito; no hay movimientos; solo ventas de contado |

## 10. Seguridad

El servidor recalcula siempre; nunca confía en el precio que envía la terminal. Cada línea con excepción guarda el identificador de su autorización. El costo unitario se guarda en la línea y solo se muestra con `cat.costo.consultar`.

## 11. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Algoritmo de precio: cada tipo de descuento, empates, vigencias, tope, margen, redondeo con impuesto incluido y desglosado (tabla de casos) |
| Integración | Confirmación completa; falla inyectada en cada paso sin dejar rastro; idempotencia; concurrencia por la última pieza; folios consecutivos; a crédito; con INV deshabilitado |
| Aceptación | AC-VEN-01 a 05, 07; AC-INV-04, 05; AC-FIN-01 |
| Rendimiento | Confirmación de 10 líneas en 2 segundos o menos (NFR-REN-03) |
| Interfaz | Venta de tres líneas sin ratón (NFR-USA-01) |

## 12. Plan técnico

Rutas relativas a `src/backend/Modulos/Ventas/` y `src/frontend/bibliotecas/ventas/`.

| Elemento | A crear |
|---|---|
| Entidades | `DocumentoVenta`, `LineaVenta`, `ReglaDescuento`; servicio de dominio `CalculadoraPrecios` |
| Contratos | `Ventas.Contratos.ICalculoPrecios`, `IConfirmacionVentas`, `IPagosDeDocumento`, `IDocumentosDeTercero` (para la vista única) |
| Contratos de entrada y salida | `CalcularPreciosPeticion`, `LineaCalculada`, `ConfirmarVentaPeticion`, `VentaConfirmadaRespuesta`, `DocumentoVentaDetalle` |
| Casos de uso | `CalcularPrecios`, `ConfirmarVenta`, `ConsultarDocumento`, `GuardarVentaEnEspera`, `RecuperarVentaEnEspera` |
| Contratos usados | `Inventarios.Contratos.IMovimientosPorDocumento`, `IExistencias`; `Finanzas.Contratos.ICredito` (opcional); `Core.Contratos.IFolios`, `IAutorizaciones` |
| Controladores | `PreciosController`, `DocumentosVentaController`, `ReglasDescuentoController` |
| Eventos | `ven.documento.confirmado` |
| Migraciones | `ven_documento`, `ven_documento_linea`, `ven_regla_descuento`; serie de folios de venta; permisos; parámetros de límites |
| Interfaz | Pantalla de venta de mostrador con búsqueda integrada, atajos, panel de cliente, diálogo de faltantes, diálogo de autorización, paso a cobro |
| Pruebas | Las de la sección 11 |

Orden: 1) calculadora de precios con su tabla de casos; 2) documento y líneas; 3) confirmación con INV; 4) contratos de confirmación y de pago para POS; 5) idempotencia y concurrencia; 6) excepciones y autorización; 7) crédito; 8) interfaz y atajos; 9) venta en espera.

## 13. Preguntas abiertas

1. Porcentajes de descuento por tipo de cliente, límite por rol y margen mínimo (DP-26).
2. Orden de desempate entre descuentos iguales.
3. ¿El tope del descuento por cliente es porcentaje o monto acumulado?
4. ¿Vendedor y cajero separados? (DP-08).

## 14. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
