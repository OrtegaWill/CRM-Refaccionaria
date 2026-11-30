# Modelo conceptual

Fase 3 — 2026-11-29 — Estado: PROPUESTO. El modelo previo de las fuentes (X-05) no está en el repositorio; este modelo se deriva de los requisitos y de los nombres de entidad que las fuentes mencionan [D-01 §12; D-05 a D-07].

Muestra los conceptos del negocio y cómo se relacionan, sin detalle de columnas. Cada concepto indica el módulo dueño.

## 1. Organización y seguridad (CORE, SYN)

```mermaid
erDiagram
    ORGANIZACION ||--o{ EMPRESA : agrupa
    EMPRESA ||--o{ SUCURSAL : opera
    ORGANIZACION ||--o{ USUARIO : emplea
    USUARIO ||--o{ ASIGNACION_ROL : recibe
    ROL ||--o{ ASIGNACION_ROL : se_asigna
    ROL ||--o{ PERMISO_DE_ROL : contiene
    SUCURSAL ||--o{ DISPOSITIVO : autoriza
    SUCURSAL ||--o{ SERIE_FOLIO : numera
    USUARIO ||--o{ AUTORIZACION : solicita_o_aprueba
    USUARIO ||--o{ REGISTRO_BITACORA : origina
    MODULO ||--o{ MODULO_HABILITADO : en_empresa_o_sucursal
```

La asignación de rol lleva un alcance: organización, empresa o sucursal.

## 2. Terceros y unidades (TER, con extensión AUT)

```mermaid
erDiagram
    TERCERO ||--o{ ROL_DE_TERCERO : tiene
    TERCERO ||--o{ CONTACTO : tiene
    TERCERO ||--o{ DIRECCION : tiene
    TERCERO ||--o| CONDICION_CLIENTE : como_cliente
    TERCERO ||--o| CONDICION_PROVEEDOR : como_proveedor
    TERCERO ||--o{ PROPIEDAD_DE_UNIDAD : posee
    UNIDAD ||--o{ PROPIEDAD_DE_UNIDAD : historial_de_propietarios
    UNIDAD ||--o| DATOS_DE_VEHICULO : extension_AUT
    DATOS_DE_VEHICULO }o--|| CONFIGURACION_VEHICULAR : es
```

Un tercero es una persona o empresa; sus roles (cliente, proveedor, prospecto) no lo duplican. La unidad es cualquier bien del cliente que se atiende; solo si la extensión automotriz está activa tiene datos de vehículo.

## 3. Catálogo comercial (CAT) y extensión automotriz (AUT)

```mermaid
erDiagram
    CONCEPTO ||--o{ CODIGO : se_identifica_con
    CONCEPTO }o--|| CATEGORIA : pertenece
    CONCEPTO }o--o| MARCA : es_de
    CONCEPTO ||--o{ PRECIO : tiene
    LISTA_PRECIO ||--o{ PRECIO : agrupa
    CONCEPTO ||--o{ EQUIVALENCIA : sustituye_o_equivale
    CONCEPTO ||--o{ VINCULO_PARTE : extension_AUT
    PARTE_REFERENCIA ||--o{ VINCULO_PARTE : corresponde
    PARTE_REFERENCIA ||--o{ APLICACION : aplica_a
    CONFIGURACION_VEHICULAR ||--o{ APLICACION : recibe
    MODELO_VEHICULO ||--o{ CONFIGURACION_VEHICULAR : en_anio_y_motor
    MARCA_VEHICULO ||--o{ MODELO_VEHICULO : fabrica
    PARTE_REFERENCIA ||--o{ REFERENCIA_CRUZADA : equivale
```

Concepto es el término general de lo que se vende o compra. Tiene tres tipos: **producto** (maneja existencias), **servicio** (mano de obra u otro; sin existencias) y **concepto comercial** (cargo: flete, diagnóstico, trabajo de un tercero). El catálogo comercial no sabe de vehículos: la compatibilidad vive entera en AUT.

## 4. Inventarios (INV) y compras (COM)

```mermaid
erDiagram
    SUCURSAL ||--o{ ALMACEN : tiene
    ALMACEN ||--o{ UBICACION : se_divide
    CONCEPTO ||--o{ SALDO : en_almacen
    ALMACEN ||--o{ SALDO : guarda
    CONCEPTO ||--o{ MOVIMIENTO : registra
    ALMACEN ||--o{ MOVIMIENTO : ocurre_en
    CONCEPTO ||--o{ RESERVA : comprometido
    DOCUMENTO_ORIGEN ||--o{ MOVIMIENTO : origina
    DOCUMENTO_ORIGEN ||--o{ RESERVA : pide
    TRASPASO ||--o{ MOVIMIENTO : salida_y_entrada
    CONTEO ||--o{ MOVIMIENTO : ajuste
    TERCERO ||--o{ COMPRA : como_proveedor
    COMPRA ||--o{ RECEPCION : se_recibe_en
    RECEPCION ||--o{ MOVIMIENTO : entrada
    RECEPCION ||--o{ DEVOLUCION_A_PROVEEDOR : origen_de
```

"Documento de origen" no es una entidad: es la referencia genérica (tipo, identificador, línea) que todo movimiento y toda reserva llevan. Puede apuntar a una venta, una recepción, un traspaso, un conteo o una línea de orden de servicio.

## 5. Ventas (VEN), caja (POS), finanzas (FIN) y fiscal (FIS)

```mermaid
erDiagram
    TERCERO ||--o{ COTIZACION : solicita
    COTIZACION ||--o{ DOCUMENTO_VENTA : se_convierte_en
    TERCERO ||--o{ DOCUMENTO_VENTA : compra
    DOCUMENTO_VENTA ||--|{ LINEA_VENTA : contiene
    CONCEPTO ||--o{ LINEA_VENTA : vendido_en
    DOCUMENTO_VENTA ||--o{ DEVOLUCION : puede_tener
    CAJA ||--o{ TURNO : abre
    TURNO ||--o{ PAGO : recibe
    DOCUMENTO_VENTA ||--o{ PAGO : se_cobra_con
    TERCERO ||--o{ ANTICIPO : deja
    ANTICIPO ||--o{ APLICACION_ANTICIPO : se_aplica_a
    DOCUMENTO_VENTA ||--o| DOCUMENTO_POR_COBRAR : a_credito
    TERCERO ||--o| LINEA_CREDITO : tiene
    DOCUMENTO_POR_COBRAR ||--o{ APLICACION_ABONO : recibe
    ABONO ||--o{ APLICACION_ABONO : se_reparte
    DOCUMENTO_VENTA ||--o| COMPROBANTE_FISCAL : se_factura_en
    COMPROBANTE_FISCAL ||--o{ COMPROBANTE_FISCAL : se_relaciona
```

El documento de venta lleva una referencia genérica a su origen (cotización, pedido, orden de servicio) y cada línea indica si ya fue surtida por ese origen.

## 6. Taller (TAL)

```mermaid
erDiagram
    TERCERO ||--o{ ORDEN_SERVICIO : solicita
    UNIDAD ||--o{ ORDEN_SERVICIO : recibe
    CITA ||--o| ORDEN_SERVICIO : origina
    ORDEN_SERVICIO ||--|| RECEPCION_UNIDAD : inicia_con
    ORDEN_SERVICIO ||--o{ HALLAZGO : diagnostico
    ORDEN_SERVICIO ||--o{ PRESUPUESTO : versiones
    ORDEN_SERVICIO ||--|{ LINEA_ORDEN : conceptos
    CONCEPTO ||--o{ LINEA_ORDEN : mano_de_obra_o_refaccion
    PRESUPUESTO ||--o{ AUTORIZACION_CLIENTE : recibe
    AUTORIZACION_CLIENTE ||--|{ LINEA_AUTORIZADA : decide_sobre
    LINEA_ORDEN ||--o{ LINEA_AUTORIZADA : autorizada_o_rechazada
    LINEA_ORDEN ||--o{ ENTREGA_REFACCION : surtido_y_devolucion
    ORDEN_SERVICIO ||--o{ ASIGNACION : tecnico_y_bahia
    TECNICO ||--o{ ASIGNACION : trabaja
    BAHIA ||--o{ ASIGNACION : ocupa
    ORDEN_SERVICIO ||--o{ ACTIVIDAD : ejecucion
    ORDEN_SERVICIO ||--o{ CONTROL_CALIDAD : revision
    ORDEN_SERVICIO ||--o| ENTREGA_UNIDAD : termina_con
    LINEA_ORDEN ||--o| GARANTIA : otorga
    ORDEN_SERVICIO ||--o{ ORDEN_SERVICIO : garantia_de
    ORDEN_SERVICIO ||--o{ EVENTO_ORDEN : bitacora
```

Relaciones hacia fuera, por referencia y no por pertenencia:

- **Entrega de refacción → movimiento de inventario**: cada entrega o devolución guarda el identificador del movimiento que generó. El movimiento guarda la línea de la orden como documento de origen.
- **Línea de orden → reserva**: la reserva guarda la línea como documento de origen.
- **Orden → documento de venta**: el documento guarda la orden como origen; la línea de la orden guarda la cantidad cobrada.

Así se mantienen separados los tres conceptos y, a la vez, enlazados en ambos sentidos.

## 7. CRM y sincronización

```mermaid
erDiagram
    TERCERO ||--o{ INTERACCION : registra
    TERCERO ||--o{ TAREA : sobre
    USUARIO ||--o{ TAREA : responsable
    TERCERO ||--o{ OPORTUNIDAD : posible_venta
    ETAPA ||--o{ OPORTUNIDAD : en
    SUCURSAL ||--o{ EVENTO_SALIDA : genera
    EVENTO_ENTRADA }o--|| SUCURSAL : recibido_de
```

Interacciones y tareas pueden referir, de forma genérica, al documento que las motivó (cotización, presupuesto, orden).

## 8. Lectura transversal

| Pregunta del negocio | Camino en el modelo |
|---|---|
| ¿Qué le hemos vendido a este cliente? | Tercero → documentos de venta |
| ¿Qué se le ha hecho a esta unidad? | Unidad → órdenes → líneas, hallazgos, garantías |
| ¿Por qué bajó la existencia de esta pieza? | Movimientos → documento de origen → usuario y terminal |
| ¿Qué piezas consumió esta orden y cuáles se cobraron? | Línea de orden: cantidades presupuestada, autorizada, consumida y cobrada |
| ¿Qué dinero entró en este turno? | Turno → pagos → documentos |
| ¿Quién autorizó este descuento? | Línea de venta → autorización |

## 9. Entidades comunes y especializaciones

| Entidad común | Especializaciones | Mecanismo |
|---|---|---|
| Tercero | Cliente, proveedor, prospecto | Roles y tablas de condiciones por rol |
| Concepto | Producto, servicio, concepto comercial | Tipo, con tabla de detalle para lo propio del producto |
| Unidad | Vehículo | Tabla de extensión con la misma llave, en AUT |
| Documento de venta | De mostrador, de orden de servicio | Referencia de origen; no hay subtipos |
| Orden de servicio | A cliente, de garantía, interna | Tipo y referencia a la orden original |
