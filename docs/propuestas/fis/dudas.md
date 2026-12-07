# Dudas — FIS, adaptador de CFDI Express (BORRADOR, 2026-12-06)

Acompaña a `iteraciones-propuestas.md` y a SPEC-FIS-002 (Borrador). Lo fiscal real y SPEC-FIS-002 están
**fuera de la delegación** (DEC-237, DEC-243 punto 12): las dudas de negocio de esta hoja no se adoptan por
omisión; las decide Ortega. Las técnicas (DT) las decide el coordinador (DEC-076 A). Ningún valor de negocio
se inventa: lo que no tiene fuente queda «pendiente de dato». Contraste con las respuestas del proveedor:
`docs/borradores/cfdi-express-respuestas.md` §6 (citas R1 a R10).

## 1. Decisiones de diseño (Ortega)

| # | Duda | Recomendación | Por qué | Si no se decide |
|---|---|---|---|---|
| DF-01 | La clave de idempotencia dura **72 h** (R1) y el diseño pedía 80. ¿Se acepta el procedimiento de consulta antes de reenviar (SPEC-FIS-002 §6.2.1) en lugar de las 80 h? | **Sí**, y seguir pidiendo 80 h o más al proveedor | Con id se consulta y nunca se reenvía; sin id y con la clave vencida se busca por serie y folio y, si no aparece, decide una persona. No hay rearmado ciego, así que no hay doble timbre; el costo es atención manual en cortes de más de 72 h con respuesta perdida | CE-5 sigue bloqueando: no se programa FX2 |
| DF-02 | No hay descuento por concepto (R5). ¿Se timbra con **precio neto por concepto** (opción A, SPEC-FIS-002 §6.1.1)? | **Sí.** `cartDiscount` reparte con un criterio sin publicar y rompe la base por línea; el concepto negativo es imposible | Respeta BR-VEN-004 (un descuento, el mayor, ya elegido por VEN) y el total de la venta | CE-13 sigue bloqueando: FX4 no empieza |
| DF-03 | R2: un 400 o 422 «indica que esa solicitud no se timbró». ¿Basta para `RechazoDefinitivo = true` (D-07)? | **No todavía.** Dejar `false` y preguntar (P-3) | La frase habla de esa respuesta, no de que no pueda timbrarse después. Con `false`, el segundo rechazo por fecha tras un envío incierto pide atención en vez de liberar la venta: más trabajo manual, ningún riesgo fiscal | Queda `false` (ya es lo especificado) |
| DF-04 | Con precio neto, el CFDI **no muestra el descuento**; F18 de SPEC-FIS-001 recomendaba mostrarlo. ¿Se acepta? | **Sí, con el contador.** El ticket lo sigue mostrando; el PDF sale de nuestro XML y no debe decir algo distinto | El proveedor no tiene campo; mostrarlo exigiría `cartDiscount` (descuadre) o esperar a que lo agregue (P-5) | Se pregunta al contador junto con F18 |
| DF-05 | ¿Se aprueba SPEC-FIS-002 con CE-13, CE-15 y la cancelación real marcadas «pendiente de dato»? | **Sí, como diseño:** permite construir FX1, FX2, FX3, FX5 y FX7 contra el falso; FX4 cierra con CE-13; la global (FX8) y encender la cancelación real esperan CE-15 y CE-10 | Adelanta lo que no depende del proveedor; la bandera `fis` sigue apagada | Nada de FX se programa (DEC-032) |
| DF-06 | ¿Se envía al proveedor el segundo mensaje (borrador §6.5)? | **Sí.** Lo envía Ortega; no lleva datos del proyecto | Cierra P-1 a P-10 | Los pendientes siguen como están |
| DF-07 | ¿Cargar el CSD de prueba **público del SAT** en el sandbox requiere CO-35? | **No.** CO-35 y D-15 rigen el certificado **del negocio**. El de prueba lo carga Ortega en su cuenta de sandbox | Es público y no compromete al negocio | CERT espera |
| DF-08 | Una llave por empresa y ambiente: varias sucursales compartirían 300 peticiones por minuto (R9). ¿Se mantiene? | **Sí en E1** (una sucursal). Revisar en V1 con el volumen real; el proveedor ajusta el tope por cuenta | Menos llaves que custodiar | Igual |

## 2. Técnicas (coordinador)

| # | Duda | Recomendación |
|---|---|---|
| DT-01 | Dónde guardar el id del proveedor y la hora del primer envío (T-H5) | `fis_comprobante.proveedor_documento_id` y `fis_cola.clave_primer_envio_en` en `fis/0007`; el id viaja como dato opaco en la solicitud y el resultado del puerto (cambio aditivo) |
| DT-02 | Margen de la vigencia (`MargenVigenciaMinutos`, T-H6) | Al menos la llamada más larga (30 s) más la diferencia tolerada entre relojes; el número lo fija el coordinador en la ficha de FX2 |
| DT-03 | Vista previa antes del primer envío de cada armado (T-H7) | Sí: evita gastar saldo en un comprobante que no cuadra; si falla, `NoEnviado` |
| DT-04 | Dónde vive el falso HTTP | En el proyecto de integración, nunca en `Fiscal.Simulador` (que sí se referencia en `Debug`); prueba de paquete `Release` en FX7 |
| DT-05 | Dónde vive `ConvertidorDeSolicitud` si FX4 empieza antes de cerrar FX3 | En `Fiscal.CfdiExpress` si FX3 ya cerró; si no, FX4 espera a FX3 (no partir reservas) |
| DT-06 | La búsqueda por serie y folio usa `q`, que no es búsqueda exacta | Filtrar en el adaptador por coincidencia exacta de serie, folio, RFC del receptor y total; recorrer todas las páginas; una búsqueda incompleta es `NoSeSabe` |
| DT-07 | `ProbarAsync` sin timbrar | `GET /v1/invoices?limit=1` y comprobar `livemode`; se certifica en sandbox |

## 3. Riesgos que deben quedar escritos en la ficha

- Ninguna prueba llama al proveedor real; la CI no tiene llaves.
- Un `sk_live_` nunca llega a un agente ni a la PC de desarrollo.
- Lo que el falso no sabe (redondeo, prorrateo, receptor, cuenta suspendida, duración de `needsReconciliation`)
  lo fija cada prueba y queda «pendiente de dato» hasta CERT.

## 4. Preguntas que siguen abiertas

### 4.1 Al proveedor (las envía Ortega; borrador en `cfdi-express-respuestas.md` §6.5)

| # | Pregunta | Bloquea | Recomendación mientras no conteste |
|---|---|---|---|
| P-1 | ¿Las 72 h de la clave cuentan desde la primera petición o desde la última? ¿Hay fecha para ampliarlas a 80 h o más? (CE-5) | Con DF-01 aceptada, no | Contar desde la primera (lo conservador) |
| P-2 | ¿Cómo y en cuánto tiempo se resuelve `needsReconciliation`? (CE-8) | No | Consulta por id con espera creciente y atención a las `fis.alerta_cola_horas` |
| P-3 | ¿Una solicitud rechazada (400, 422) puede timbrarse después por cualquier vía? (D-07) | No | `RechazoDefinitivo = false` |
| P-4 | ¿Qué regla de redondeo usan por concepto con `lineDecimals` 6 y cómo prorratean `cartDiscount`? (CE-13) | **Sí, FX4** | Certificar con `preview` en sandbox; no se supone ninguna |
| P-5 | ¿Planean descuento por concepto? (CE-13) | No | Precio neto (DF-02) |
| P-6 | En la global, ¿cómo se expresa una venta con 16 %, 0 % y exentos? (CE-15) | **Sí, la global** | No se construye FX8 |
| P-7 | Cancelación: aceptación del receptor y duración de `cancel_pending`; ¿una cancelación rechazada consume timbre?; ¿cómo responden si hay relacionados? (CE-10) | Sí para encender la cancelación real | Clave nueva solo tras respuesta definitiva; `cancel_pending` a atención por tiempo |
| P-8 | ¿Qué código devuelve una cuenta suspendida? (CE-8) | No | Lo no listado es `NoSeSabe` |
| P-9 | ¿Las llaves caducan? ¿Hay llaves con permisos limitados? (CE-3) | No | Rotación manual: crear, guardar, probar, revocar |
| P-10 | ¿Sigue el límite de 1 MB por cuerpo? ¿La vista previa necesita clave de idempotencia y cuenta contra las 300 por minuto? (CE-12) | No | Suponer que sí cuenta |

### 4.2 A Ortega

| # | Pregunta | Recomendación |
|---|---|---|
| O-1 | DF-01 a DF-08 de esta hoja | Las recomendaciones de §1 |
| O-2 | ¿Aprueba SPEC-FIS-002 (DF-05)? Texto sugerido: «Apruebo SPEC-FIS-002 como diseño, con las recomendaciones DF-01 a DF-08 de `docs/propuestas/fis/dudas.md`; lo marcado "pendiente de dato" sigue pendiente; `fis` sigue apagada.» | Aprobar como diseño |
| O-3 | Crear la cuenta de sandbox y la llave `sk_test_`, y registrar el emisor de prueba (ningún agente lo hace) | Hacerlo antes de que cierre FX3, para que CERT no espere |
| O-4 | **Contador** (fuera del repositorio): CO-28 (el proveedor y sus dos PAC son aceptables), CO-29 (casos de certificación), CO-35 (que el proveedor tenga el CSD y selle), F8 (tope del ajuste de centavos), F18 y DF-04 (factura sin descuento visible), DEC-142 (redondeo), la global con varias tasas | Llevarlas juntas en una sola sesión; sin CO-35 no se carga el CSD real |
| O-5 | **Datos fiscales del emisor** (RFC, razón social, régimen, código postal de expedición, series): se capturan en la instalación del cliente, nunca en el repositorio (DEC-126, DEC-128) | Pedirlos al cliente con el contador (DEC-243 punto 11) |
| O-6 | **CSD del negocio:** quién lo carga en el proveedor y cuándo (CO-27, CO-35, D-15). Nadie del equipo lo recibe ni lo ve | El dueño o el contador, directamente en el tablero del proveedor, después de CO-35 y de CERT |
| O-7 | Contrato, nivel de servicio, costo por timbre y saldo inicial: fuera del repositorio (CE-14, DEC-128) | Acordar por escrito el soporte; no hay SLA garantizado (R10) |
| O-8 | Aviso de privacidad del negocio: debe cubrir que los datos fiscales del cliente van al proveedor y a sus PAC (CE-14) | Revisarlo con el contador o el abogado del cliente antes de encender |
