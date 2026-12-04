# Precisiones pendientes al 2026-12-03

Decisiones que los programadores tomaron sin texto en la especificación y contratos construidos que difieren de ella. Origen: fichas, relevos y revisiones de IT-068, IT-072, IT-075, IT-079, IT-084, IT-088, IT-090, IT-091 e IT-092. Nada aquí está decidido y ninguna especificación ni el registro de decisiones se modificó.

**Cómo se comprobó.** Cada punto se cotejó por lectura contra la especificación en `main` y, donde hacía falta, contra el código de la rama. No se compiló ni se probó nada. IT-068, IT-075 e IT-088 están integradas. IT-072, IT-079, IT-084, IT-090, IT-091 e IT-092 siguen en su rama: lo suyo puede cambiar antes de integrarse. Cuando el origen dice «rama», la ficha completa está en esa rama y no en `main`; IT-084 tiene además cambios sin confirmar en `/root/wt/IT-084`.

Especificaciones citadas, en `refaccionarias-platform/docs/08-specifications/`: SPEC-FIS-001, SPEC-VEN-003 y SPEC-REP-001.

## 1. Decide el dueño

**D1. Un anticipo se recibe sin cambio.**
- Hoy: el cuerpo del cobro no trae importe objetivo; el anticipo vale todo lo entregado.
- Especificación: SPEC-VEN-003 §5.1, «Recibir»: el importe es lo que se paga menos el cambio.
- Recomendación: agregar el importe del anticipo al cobro y dar cambio en efectivo, antes de construir su pantalla.
- Origen: `docs/iteraciones/IT-084.md`; código `Caja.Aplicacion/Anticipos.cs` (rama `iter/IT-084-tal-anticipos`).

**D2. Una venta a «público en general» no se puede facturar a quien la pide.**
- Hoy: cualquier receptor distinto del cliente de la venta responde 422 `fis.receptor.no_es_el_cliente`; el código anota que aún no reconoce al público en general (falta el contrato con TER).
- Especificación: SPEC-FIS-001 §6.1, punto 6 y F15: justo ese caso sí se admite.
- Recomendación: construir el reconocimiento antes de encender `fis`; sin él, la venta de mostrador anónima no tiene factura individual.
- Origen: `docs/iteraciones/IT-072.md`; código `Comprobantes/SolicitarComprobante.cs` (rama `iter/IT-092-fis-global`).

**D3. Se factura sin vista previa.**
- Hoy: el servidor no tiene `POST /comprobantes/revisar` y el diálogo factura sin mostrar conceptos ni totales antes.
- Especificación: SPEC-FIS-001 §6.1, puntos 6 y 17 (el diálogo muestra la vista previa de `revisar`).
- Recomendación: construir la ruta y la vista previa antes de encender `fis`; un comprobante no se edita.
- Origen: `docs/iteraciones/IT-091.md` (rama `iter/IT-091-fis-pantallas`).

**D4. La factura global no se emite sola ni avisa que vence.**
- Hoy: el parámetro `fis.global_automatica` existe sin uso y el aviso al acercarse a las 24 horas del cierre no está hecho.
- Especificación: SPEC-FIS-001 §6.1, puntos 2, 5 y 12; la emisión automática depende de F5.
- Recomendación: aceptar que la emisión sea a mano, y exigir el aviso de 24 horas antes de encender `fis`.
- Origen: `docs/iteraciones/IT-092.md` (rama `iter/IT-092-fis-global`).

**D5. Un segundo rechazo por fecha libera la venta, aunque antes hubiera un envío incierto.**
- Hoy: se vuelve a fechar una sola vez; el segundo rechazo pasa a `rechazado` y la venta se puede facturar de nuevo o entrar a la global.
- Especificación: sigue la regla general del punto 8; la revisión señala el riesgo como heredado de la especificación (se confía en que «rechazado» es definitivo).
- Recomendación: exigir al PAC (F2) que su rechazo sea definitivo y, mientras no conste, dejar con atención el caso con envío incierto.
- Origen: `docs/iteraciones/IT-072-revision.md`, ciclo 2.

**D6. Los anticipos quedan sin comprobante de caja.**
- Hoy: pendientes el comprobante de caja, la aplicación al crear un documento por origen (`anticiposAAplicar`) y la sección en la ficha del cliente.
- Especificación: SPEC-VEN-003 §5.1 («Anticipos», aplicación automática) y T8.
- Recomendación: no ofrecer anticipos en pantalla hasta que haya comprobante para el cliente.
- Origen: `docs/iteraciones/IT-084.md`, relevo 1.

## 2. Para el contador

Se suman a `docs/cuestionario-contador.md`, que no se editó.

**C1. Forma de pago de la global cuando la venta mayor tiene empate o no tiene pagos.**
- Hoy: la propuesta sale sin forma y emitir responde 422 `fis.forma_pago.requerida`; `POST /globales` no admite capturarla, así que ese periodo no se puede emitir.
- Especificación: punto 12 (forma de la venta de mayor importe); no dice qué hacer en empate.
- Recomendación: que el contador fije la regla y, entretanto, permitir capturar la forma entre las empatadas.
- Origen: `docs/iteraciones/IT-092.md` (rama); `Globales/FacturaGlobal.cs`. Relacionada con la pregunta 16.

**C2. Toda venta sin impuestos queda fuera de la global.**
- Hoy: la selección no pasa el objeto de impuesto de la venta al armado, que la excluye aunque el concepto o la categoría lo tengan definido.
- Especificación: puntos 10 y 12: toma `ObjetoImp` de sus datos y solo se excluye si no está definido.
- Recomendación: corregir en IT-092 antes de integrar, y preguntar qué va cuando las líneas de una venta tienen objetos distintos.
- Origen: `docs/iteraciones/IT-092.md` (rama); `Globales/SeleccionDeGlobal.cs` y `Fiscal.Dominio/Armado/ArmadorDeGlobal.cs`. Relacionada con la pregunta 6.

**C3. La representación impresa lleva solo claves, sin las descripciones del catálogo.**
- Especificación: punto 16 fija el contenido mínimo y no habla de descripciones junto a las claves.
- Recomendación: preguntar si las claves solas bastan; si no, agregar las descripciones desde la versión de catálogo del comprobante.
- Origen: `docs/iteraciones/IT-090.md` (rama `iter/IT-090-fis-impresa`). Relacionada con la pregunta 14.

## 3. Técnicas menores (las resuelve el coordinador)

### Configuración fiscal (IT-064 en servidor, IT-068 en pantalla)

| # | Qué difiere o falta de texto | Contra la especificación (SPEC-FIS-001 §6.1) | Recomendación | Origen |
|---|---|---|---|---|
| T1 | Certificados, claves, unidades, impuestos y formas llegan como `{ datos }` sin paginar | Punto 3 pide `{ datos, pagina, tamano, total }` | Escribir la excepción: son listas cortas; paginar solo claves por concepto si crece | `IT-068.md` |
| T2 | Forma de `GET /claves-concepto/faltantes` | Puntos 6 y 15 nombran la ruta, sin forma | Copiar la forma construida al punto 6 | `IT-068.md` |
| T3 | El alta de certificado pide `esDeSello` y el retiro `{ version }` | Punto 14 prevé la declaración expresa; no nombra los campos | Escribir los dos campos | `IT-068.md` |
| T4 | Códigos `fis.certificado.ya_registrado` y `fis.certificado.transicion_invalida` | No están en la tabla de errores del punto 6 | Agregarlos | `IT-068.md` |
| T5 | `GET /preparacion` no manda `fis.certificado_alerta_dias`; la pantalla usa 60 fijo (los avisos de 30, 15 y 7 se atendieron en la rama de IT-073) | Puntos 5 y 14: es un parámetro | Mandarlo en `preparacion` | `IT-068.md`; `IT-073.md` (rama) |
| T6 | Carpetas `app/fiscal` y `nucleo/fiscal` | Punto 17 dice `app/facturacion` y `nucleo/facturacion` | Corregir la especificación a `fiscal` | `IT-068.md` |

### Solicitud, cola y consultas (IT-072, IT-091)

| # | Qué difiere o falta de texto | Contra la especificación (SPEC-FIS-001 §6.1) | Recomendación | Origen |
|---|---|---|---|---|
| T7 | El folio se pide antes de insertar | Se contradice sola: el punto 8 lo pone antes de insertar y el cierre del punto 7 «al final» | Dejar el código y corregir la frase del punto 7 | `IT-072.md`, relevo 3 |
| T8 | `CuentaDetenida` no cuenta como «consta que no salió» para volver a armar | El punto 8 solo nombra `NoEnviado` y `NoDisponible` | Dejarlo (lado seguro) y decirlo en el punto 8 | `IT-072.md`, relevo 6 |
| T9 | Al volver a armar se usa el certificado activo; sin él, pide atención | Sin texto (el punto 14 solo dice que lo en cola conserva su sello) | Escribirlo en el punto 8 | `IT-072.md`, relevo 6 |
| T10 | Código nuevo 422 `fis.comprobante.no_descargado`; un 409 asignado a mano en la ruta | No está en la tabla de errores | Agregar el código y revisar el 409 con la convención común | `IT-072.md`, relevo 7 |
| T11 | Columna `fis_comprobante_documento.documento_folio` (la global la llena) y número de parte en `fis/0003` | `documento_folio` no está en la tabla del punto 5 | Agregar las columnas al punto 5 y al modelo | `IT-072.md`, relevo 8; `IT-092.md` (rama) |
| T12 | El comprobante devuelve `acciones` vacía | Punto 6: dice qué puede hacer el usuario | Llenarla en la iteración F, junto con las rutas | `IT-072.md`, relevo 8 |
| T13 | `GET /cola` pide consultar | §6.1 coincide con el código; `catalogo-api.md` dice `fis.factura.emitir` (el relevo señala también §5) | Vale §6.1; corregir los otros dos textos | `IT-072.md`, relevo 8 |
| T14 | Los filtros `desde` y `hasta` comparan la creación en hora universal | El punto 6 no dice campo ni zona | Filtrar por la fecha local de la sucursal | `IT-072-revision.md` |
| T15 | Un timbre de un armado anterior queda «no reconocido» | El punto 8 compara con nuestro sello, sin decir cuál armado | Comparar contra todos los `sellado` guardados | `IT-072-revision.md` |
| T16 | Falta la llave `fis_comprobante_documento` a `ven_devolucion` en `modelo-logico.md` §8 | El punto 5 sí la pide | Agregar la fila | `IT-072.md`, relevo 2 |
| T17 | Faltan `/acuse` y, en la pantalla, facturar desde pendientes. `/documentos/{id}` y `/cola/reanudar` ya están en la rama | Puntos 6 y 17 | `/acuse` con F; pendientes con P3 | `IT-072.md`; `IT-072-revision.md`; `IT-090.md` (rama) |

### Catálogos, idempotencia, reportes e impresión (IT-075, IT-079, IT-088, IT-090, IT-092)

| # | Qué difiere o falta de texto | Contra la especificación | Recomendación | Origen |
|---|---|---|---|---|
| T18 | La columna de fin de vigencia es obligatoria en las hojas; si falta, la conversión se detiene | SPEC-FIS-001 punto 15: sin texto | Escribirlo | `IT-075.md` |
| T19 | La huella de la versión incluye el original, la fecha y los CSV; carga en una sola transacción | Punto 15: «compara filas y SHA-256», sin decir de qué | Escribir la composición de la huella | `IT-075.md` |
| T20 | `cargar-catalogos-fiscales <zip> [--reactivar]`: sin la opción no reactiva ni retrocede de publicación | Punto 15 no la menciona; tampoco los LEEME de Fiscal ni del instalador | Documentarla en los tres | `IT-088.md`; `IT-088-revision.md` |
| T21 | Si la carga se omite por ser anterior, el instalador dice «al día»; sin límite de cargas grandes a la vez | Sin texto | Mensaje propio; el límite, solo si la medición lo pide | `IT-088-revision.md` |
| T22 | El tope del cuerpo con clave de idempotencia es el que declara cada ruta (1 MB si no declara); una ruta con tope menor corta en el suyo | SPEC-CORE-002 y `catalogo-api.md` no fijan tope | Escribir la regla en `catalogo-api.md` | `IT-088.md` |
| T23 | La exportación pide partes de 20,000 filas | SPEC-REP-001 §6.1: «Tomar hasta 5,000 al exportar» | Actualizar el contrato a 20,000 | `IT-079.md` (rama); `GeneradorDeArchivoDeReporte.cs` |
| T24 | No se recorre por llave ni se calculan los totales una vez; 200,000 filas bajan de 133.7 a 18.4 s con unos 219 MB retenidos | Pendiente de la cola (fila 5f), no de la especificación | Aceptar los 18 s y medir el rechazo sin costo (copia el conjunto completo) | `IT-079.md` (rama); `IT-079-revision.md` |
| T25 | La representación impresa no lleva código QR (falta biblioteca aprobada) | Punto 16 y T3: basta el folio fiscal; se recomienda llevar ambos | Aprobar una biblioteca MIT y agregarlo | `IT-090.md` (rama) |
| T26 | La clave de periodicidad se halla por la descripción «Diario» o «Mensual» del catálogo | Punto 12: las claves salen del catálogo, sin decir cómo | Dejarlo con una prueba contra la versión cargada | `IT-092.md` (rama) |

### Anticipos (IT-084)

| # | Qué difiere o falta de texto | Contra la especificación (SPEC-VEN-003 §5.1) | Recomendación | Origen |
|---|---|---|---|---|
| T27 | Al devolver la venta se regresa primero la aplicación más reciente | Fija el orden entre caja, saldo a favor y anticipos, no entre anticipos | Escribirlo así | `IT-084.md`, relevo 1 |
| T28 | Sin saldo, el estado es `aplicado` si algo se aplicó; si no, `devuelto` | Nombra los estados; no dice el caso mixto | Escribirlo así | `IT-084.md`; `Ventas.Aplicacion/Anticipos.cs` (rama) |
| T29 | Aplicar a un documento de otro cliente responde 422 `core.datos_invalidos` | Exige mismo cliente, sin código | Darle código propio `ven.anticipo.*` | `IT-084.md`; `Ventas.Aplicacion/Anticipos.cs` (rama) |
| T30 | El motivo al recibir queda solo en bitácora | La especificación ya anota que el modelo no lo guarda (pendiente del coordinador) | Agregar la columna antes de que haya datos | `IT-084.md`, relevo 1 |

## 4. Revisado y no listado

Aparece en las fichas como decisión o duda, pero la especificación ya lo cubre: el código `fis.receptor.no_es_el_cliente` (D2 trata solo su alcance); el SHA-256 de cada envío; resolver a mano solo un `porConfirmar` con atención; buscar al arrancar lo pendiente si el PAC lo admite; 409 al repetir `devolucionId`; no ofrecer la global semanal (F5); estados y marcas de la representación impresa; y la falta de las rutas del proveedor, que dependen del PAC.

## Añadida después: decisión de IT-093

**D7. Instalación nueva sobre una base que ya tiene datos.** SPEC-INS-001 no lo define y no hay ADR del instalador. Recomendación: si los datos son de otra aplicación o de otro código de sucursal, negarse; si son del mismo código, avisar y exigir `--confirmo-base-con-datos` (`-ConfirmoBaseConDatos` en Windows), y anotarlo en SPEC-INS-001 §5. Mientras no se decida, con el cliente se usa el MySQL que pone el instalador.
