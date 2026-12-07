# Hoja para el contador: datos fiscales y validaciones (PLANTILLA, sin datos reales)

Para llenar fuera del repositorio. Este archivo solo trae las preguntas; las respuestas y los datos reales **no se
guardan en el repositorio** (público; DEC-126, DEC-128). Las respuestas de validación se resumen al coordinador sin
nombres ni cifras del negocio.

## A. Datos del emisor (se capturan al instalar en el servidor del negocio, nunca en el repositorio)

| # | Dato | Para qué sirve | Lo llena el contador |
|---|---|---|---|
| A1 | RFC del emisor | Emisor del CFDI | |
| A2 | Razón social (tal como está en la constancia de situación fiscal) | Nombre del emisor | |
| A3 | Régimen fiscal (clave del catálogo del SAT) | Régimen del emisor | |
| A4 | Código postal del lugar de expedición (por sucursal, si difiere) | Lugar de expedición | |
| A5 | Series y folios por sucursal (letra y número inicial; ya existen series de venta en el sistema) | Serie y folio del CFDI | |
| A6 | Certificado de sello digital (CSD): `.cer`, `.key` y contraseña, con su vigencia | Sellar los CFDI | Se carga **solo** en el sistema o en el panel del proveedor, por el dueño o el contador. Nadie del equipo lo recibe ni lo ve |
| A7 | Correo al que el sistema envía avisos fiscales (si lo habrá) | Avisos | |

## B. Validaciones que el contador debe responder

| # | Pregunta | Contexto | Recomendación del equipo |
|---|---|---|---|
| B1 (CO-28) | ¿Es aceptable el proveedor de timbrado y sus dos PAC autorizados? | El proveedor timbra con dos PAC y conmuta si uno cae | Validar que ambos estén autorizados por el SAT |
| B2 (CO-35) | ¿Está bien que el proveedor tenga el CSD y selle en nombre del negocio? | El proveedor usa el CSD solo para sellar | Sin su visto bueno no se carga el CSD real |
| B3 (CO-29) | Casos de certificación: ¿qué documentos de prueba quiere ver timbrados (factura, nota de crédito, global, cancelación con y sin sustitución)? | Se prueban en el sandbox con datos públicos de prueba del SAT | Que dé la lista; el equipo la ejecuta |
| B4 (F18, DF-04) | El proveedor no maneja descuento por concepto: se timbra con precio neto y el CFDI **no muestra el descuento** (el ticket sí). ¿Es válido y aceptable para el negocio? | Evita descuadres de centavos | Aceptar con su visto bueno |
| B5 (DEC-142, F8) | Redondeo: nada se lleva a centavos por línea, solo el total, mitad hacia arriba. ¿Es correcto? ¿Qué tolerancia acepta en el ajuste de centavos entre el total de la venta y el timbrado? | El total timbrado debe ser exactamente el de la venta | Que fije la regla; sin valor inventado |
| B6 (CE-15) | Factura global con ventas a 16 %, 0 % y exentas: ¿cómo debe presentarse? El proveedor solo acepta una tasa de IVA por concepto | Define cómo se arma la global | Pendiente de la respuesta del contador y del proveedor |
| B7 | Periodicidad de la factura global (diaria, semanal o mensual) y día de corte | Parámetro `fis.global_periodicidad` | Que elija; la bimestral no se ofrece |
| B8 | Público en general: ¿qué RFC genérico, régimen y uso de CFDI aplican hoy a la global y a las ventas sin datos fiscales? | BR-FIS-001: sin datos fiscales válidos va a la global | Que confirme los vigentes |
| B9 | Plazo máximo para pedir una factura después de la venta | Define cuánto tiempo queda abierta la autofactura | Pendiente de dato |
| B10 | Notas de crédito: uso para devoluciones y descuentos posteriores; relación con la factura original (tipo 01 y 07 y relación 04) | BR-FIS-003 | Que valide el esquema |
| B11 | Cancelación: motivos 01 a 04, sustitución, aceptación del receptor y plazos aplicables | Cada cancelación consume un timbre | Que confirme las reglas vigentes |
| B12 | Claves de producto y unidad: ¿quién y con qué criterio asigna las claves del catálogo del SAT a los conceptos del catálogo comercial? | No se inventan: se necesita un criterio y una fuente | Que defina el criterio o un mapeo base |
| B13 | Tasas e impuestos que aplican al catálogo: IVA 16 %, 0 %, exento; ¿hay IEPS u otros? ¿Retenciones? | Cálculo de impuestos del CFDI | Que liste los que aplican |
| B14 | Aviso de privacidad: debe cubrir que los datos fiscales del cliente viajan al proveedor y a sus PAC | CE-14 | Que lo revise con el abogado del negocio |
| B15 | Conservación: el proveedor guarda los comprobantes 5 años; el negocio conserva además su copia del XML y del PDF. ¿Hay algo más que exija la norma? | Respaldo y retención | Que confirme |

## C. Cómo se entregan las respuestas

- **Datos A1 a A5:** el dueño o el contador los capturan en la pantalla de configuración fiscal del sistema, en el
  servidor del negocio. No se envían por chat ni se guardan en archivos del repositorio.
- **CSD (A6):** solo en el sistema o en el panel del proveedor, después de que el contador responda B2 y de que pase
  la certificación en el sandbox. Si algún día debe quedar en un archivo, va en `/root/.secrets/` con permisos 600.
- **Respuestas B1 a B15:** el dueño las resume al coordinador en texto, sin RFC, nombres ni cifras del negocio.
  El coordinador las convierte en decisiones del registro y en pruebas.

Las iteraciones del PAC (FX1 a FX7) se construyen contra un servidor falso y no esperan estas respuestas, salvo
B4, B5 y B6 (descuento, redondeo y global), que cierran FX4 y la factura global.
