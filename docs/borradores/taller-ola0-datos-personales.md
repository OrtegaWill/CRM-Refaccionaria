# Taller (E2), ola 0: borrador del inventario de datos personales (B7)

IT-264, 2026-12-04. **Borrador** para el diccionario de datos §18 (hoy una sola fila de TAL: «Nombre de quien autoriza y de quien recibe, firmas, fotografías de la unidad»). Sale de SPEC-TAL-001 a 004 §6.1 (todo **planeado**: no hay tablas `tal_`). No fija plazos ni políticas. No sustituye la asesoría legal (NFR-PRO-02).

## 1. Texto propuesto para la fila TAL de §18

| Módulo | Datos personales | Finalidad |
|---|---|---|
| TAL | Copia del nombre del cliente; placa, número de serie e identificador de la unidad; nombre de quien acepta la recepción, de quien autoriza y de quien recibe; firmas y evidencia de autorización; fotografías de la unidad y del trabajo; pertenencias y daños; borradores de recepción; texto libre capturado; identificación del personal que atiende, ejecuta, surte, revisa y entrega, con sus tiempos de trabajo | Evidencia y control del servicio; operación y auditoría |

## 2. Detalle por tabla

| Tabla o elemento | Campos | De quién | Finalidad propuesta |
|---|---|---|---|
| `tal_orden` | `cliente_nombre`, `cliente_id`, `unidad_identificador`, `unidad_descripcion`, `unidad_vehiculo`, `unidad_placa`, `unidad_numero_serie` | Cliente | Identificar la orden; copia al abrir |
| `tal_orden` | `motivo_ingreso`, `sintomas`, `motivo_cancelacion` (texto libre); `asesor_id` | Cliente (lo que se escriba); personal | Describir el servicio; auditoría |
| `tal_recepcion` | `aceptacion_nombre`, `aceptacion_archivo_id` (firma), `aceptacion_momento` | Quien acepta | Constancia de cómo llegó la unidad |
| `tal_recepcion` | `condiciones`, `observaciones`, `lectura_menor_nota`, `sin_aceptacion_motivo`, `lectura_uso`; `recibio_id` | Cliente; personal | Estado de ingreso |
| `tal_verificacion_respuesta`, `tal_pertenencia` | `respuesta`, `nota`, `descripcion` | Cliente (pertenencias) | Constancia y reclamos |
| `tal_recepcion_borrador` | `contenido` (JSON: el cuerpo de la recepción a medias), `titulo`, `usuario_id` | Cliente; personal | No perder la captura. No publica eventos |
| `tal_cita` | `cliente_nombre`, `unidad_descripcion`, `motivo`, `momento` | Cliente | Agenda (solo si se construye OC-21) |
| `tal_autorizacion` | `autorizo_nombre`, `medio`, `evidencia_archivo_id` (firma o captura del mensaje), `observaciones`; `registro_id` | Quien autoriza; personal | Respaldo de lo autorizado. Una captura de mensaje puede traer teléfono o conversación |
| `tal_entrega` | `recibio_nombre`, `aceptacion_archivo_id`, `sin_aceptacion_motivo`; `entrego_id` | Quien recibe; personal | Constancia de entrega |
| `tal_tecnico`, `tal_asignacion` | `usuario_id`, `especialidades`, `motivo_cambio` | Personal | Asignar trabajo |
| `tal_actividad`, `tal_actividad_tramo` | `tecnico_id`, `inicio`, `fin`, `minutos_reales`, `observaciones`, motivos de pausa y corrección, `archivos` | Personal | Ejecución y tiempos |
| `tal_entrega_refaccion`, `tal_control_calidad`, `tal_orden_evento` | `tecnico_id`, `almacenista_id`, `reviso_id`, `usuario_id`, `nota`, `observaciones` | Personal | Auditoría |
| Archivos de CORE | `tal_orden_ingreso`, `tal_orden_firma_ingreso`, `tal_hallazgo`, `tal_orden_autorizacion`, `tal_orden_proceso`, `tal_orden_terminado`, `tal_orden_firma_entrega` | Cliente (pueden verse placa, serie, personas u objetos) | Evidencia |
| Comprobante PDF de recepción y demás impresos | Los datos anteriores | Cliente | Entrega al cliente |
| Eventos (`tal.orden.abierta`, `tal.orden.actualizada`, `tal.cita.guardada`, etc.) | `clienteNombre`, `unidad`, recepción | Cliente | Bandeja de salida; con sincronización (V1) salen de la sucursal |
| Bitácora de CORE y respaldos | Lo que cada operación registre | Ambos | Auditoría y recuperación |

La lista de columnas debe repasarse contra la migración real al integrar cada iteración. Los demás textos libres (motivos, descripción de hallazgos) pueden contener datos personales aunque no se pidan.

## 3. Controles ya aprobados (no se proponen nuevos)

- Fotografías y firmas solo con permiso sobre la orden (NFR-PRO-04); las firmas y la evidencia de autorización piden `tal.orden.consultar_todas` (SPEC-TAL-001 §6.1, punto 6).
- La pantalla reduce la imagen y quita la ubicación antes de subirla (mismo punto).
- `tal_orden_evento.detalle` va sin importes ni datos personales (modelo común D); su `nota` es texto libre.
- En E2 no se borra ninguna fotografía ni firma; el plazo de conservación espera asesoría legal (DEC-209, D7; bloqueo B8).
- Borradores de recepción: ver T6 en `taller-ola0-tecnicas-historias.md`.

## 4. Fuera de la fila TAL

TER ya declara identificadores de unidades. Convendría que la fila de TER o la de AUT nombre expresamente placa y número de serie si AUT los guarda (no comprobado en IT-264).

## 5. Preguntas

| # | A quién | Pregunta |
|---|---|---|
| B7-1 | Dueño del producto, con asesoría legal | El expediente de la unidad muestra órdenes de propietarios anteriores, con el campo `cliente` (SPEC-TAL-001 §6.1, punto 4; BR-TER-004). ¿Puede verse el nombre del propietario anterior? |
| B7-2 | Dueño del producto, con asesoría legal | ¿Qué aviso de privacidad o consentimiento acompaña la firma y las fotografías? (textos: pregunta 5 del cuestionario del cliente) |
| B7-3 | Asesoría legal | Plazo de conservación de fotografías y firmas (D7), y del resto de lo listado, incluidos respaldos |
| B7-4 | Coordinador | ¿Los tiempos y la identificación del personal entran en §18 como dato personal? Recomendación: sí |
