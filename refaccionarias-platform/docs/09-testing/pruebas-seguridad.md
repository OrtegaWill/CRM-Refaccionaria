# Pruebas de seguridad

Fase 5 — 2026-11-29 — Estado: PROPUESTO

Verifican `04-architecture/arquitectura-seguridad.md` y los requisitos NFR-SEG, NFR-AUD y NFR-PRO. Las marcadas "plantilla" se generan para cada recurso u operación (`estrategia-pruebas.md` §5).

## 1. Identidad y sesión

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-01 | Petición sin token de usuario | 401 | NFR-SEG-06 |
| PS-02 | Token de usuario alterado o vencido | 401 | NFR-SEG-06 |
| PS-03 | Usuario válido sin PC autorizada (sin prueba de posesión válida, ADR-016), o con PC suspendida, revocada, pendiente o de otra sucursal | 403 | BR-SYN-001 |
| PS-04 | Código de enrolamiento vencido, reutilizado o adivinado por fuerza bruta | Rechazo; bloqueo por intentos | BR-SYN-002 |
| PS-05 | Cinco contraseñas incorrectas | Bloqueo temporal; registro en bitácora | NFR-SEG-03 |
| PS-06 | Usuario bloqueado con sesión activa | La siguiente petición se rechaza | FR-CORE-004 |
| PS-07 | Token de renovación usado desde otro dispositivo | Rechazo y cierre de la sesión | ADR-010 |
| PS-08 | Contraseñas en la base | Ninguna recuperable; derivación con sal | NFR-SEG-01 |

## 2. Autorización y aislamiento

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-09 | Plantilla: cada operación sin su permiso | 403 | NFR-SEG-06 |
| PS-10 | Plantilla: cada recurso leído, modificado y listado por un usuario de otra sucursal y de otra empresa | 404; nunca aparece en listados | BR-CORE-001 |
| PS-11 | Enviar en el cuerpo o en la ruta una empresa o sucursal distinta de la sesión | Se ignora o se rechaza; nunca se usa | BR-CORE-002 |
| PS-12 | Identificadores de otra empresa dentro del cuerpo (cliente, concepto, almacén ajenos) | 404 o 422 | BR-CORE-001 |
| PS-13 | Operación de un módulo deshabilitado | 403 | BR-CORE-008 |
| PS-14 | Terminal de tipo bodega abre la caja | 403 | BR-SYN-003 |
| PS-15 | Cambio de rol con sesión activa | Efecto en la siguiente petición | ADR-010 |
| PS-16 | Toda ruta declara permiso | El arranque falla si alguna no lo declara | NFR-SEG-06 |
| PS-17 | Mecánico consulta una orden donde no está asignado | 404 | `permisos.md` §4 |
| PS-18 | Mecánico consulta una orden propia | No recibe precios ni datos de crédito | `permisos.md` §4 |
| PS-19 | Cajero consulta el turno de otro cajero | 404 | `permisos.md` |
| PS-20 | Usuario sin permiso de costos consulta producto, venta y reportes | Sin costo ni margen en ninguna respuesta | `permisos.md` §4 |

## 3. Control interno

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-21 | El solicitante aprueba su propia excepción | Rechazo (parámetro apagado) | BR-CORE-011 |
| PS-22 | Autorizador con límite insuficiente | Rechazo | FR-CORE-009 |
| PS-23 | Reutilizar una autorización en otra operación u otro documento | Rechazo | FR-CORE-009 |
| PS-24 | Autorización vencida | Rechazo | FR-CORE-009 |
| PS-25 | Quien contó autoriza las diferencias de su conteo | Rechazo | BR-INV-005 |
| PS-26 | El técnico que ejecutó aprueba la calidad | Rechazo (parámetro encendido) | BR-TAL-018 |
| PS-27 | La terminal envía un precio menor al calculado, sin autorización | 428; nunca se confirma con ese precio | BR-VEN-005 |
| PS-28 | La terminal envía totales alterados | El servidor recalcula; rechazo si difieren | BR-VEN-007 |
| PS-29 | Entregar una refacción con una línea no autorizada manipulando el identificador | 422 | BR-TAL-003 |
| PS-30 | Modificar o borrar un movimiento de inventario, un registro de bitácora o una autorización del cliente por cualquier ruta | No existe la operación; la cuenta de base de datos no tiene el privilegio | BR-INV-001, BR-CORE-012 |

## 4. Auditoría

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-31 | Plantilla: cada acción sensible de `permisos.md` | Registro con usuario, terminal, momento, valores y autorización | NFR-AUD-01 |
| PS-32 | Inicio de sesión, fallo, bloqueo, enrolamiento, bloqueo de terminal | Registrados | NFR-AUD-01 |
| PS-33 | Desde un movimiento, un pago y un comprobante se llega a documento, usuario y terminal | Cadena completa | NFR-AUD-03 |
| PS-34 | La bitácora y los registros técnicos no contienen contraseñas, tokens, llaves ni certificados | Sin hallazgos en la búsqueda automática | NFR-OBS-04 |

## 5. Protección de datos y secretos

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-35 | Tráfico entre terminal y servidor, y entre sucursal y central | Solo TLS 1.2 o superior | NFR-SEG-02 |
| PS-36 | Búsqueda de secretos en el repositorio y en los artefactos | Cero hallazgos | NFR-SEG-05 |
| PS-37 | Certificados y credenciales del emisor | No se devuelven por ninguna ruta; cifrados en reposo | BR-CORE-010 |
| PS-38 | Respaldo externo | Cifrado; no restaurable sin la llave | NFR-PRO-03 |
| PS-39 | Fotografías y firmas con una dirección directa del archivo de una orden ajena o no asignada al usuario; sin el código de permiso de la entidad responde 403 (DEC-331, D-1) | 404 con orden ajena o no asignada (sin enumerar); 403 sin permiso | NFR-PRO-04 |
| PS-40 | Datos de prueba | Sin datos personales ni fiscales reales | NFR-SEG-07 |

## 6. Entrada y aplicación web

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-41 | Inyección en búsquedas, filtros y ordenamientos | Sin efecto; consultas parametrizadas | NFR-SEG-08 |
| PS-42 | Contenido activo en nombres, observaciones y diagnósticos | Se muestra como texto | NFR-SEG-08 |
| PS-43 | Carga de archivos: tipo falso, tamaño excesivo, nombre con rutas | Rechazo; el nombre guardado lo asigna el servidor | FR-CORE-016 |
| PS-44 | Importaciones con fórmulas o contenido malicioso en hojas de cálculo | Tratado como texto; exportaciones sin fórmulas ejecutables | NFR-SEG-08 |
| PS-45 | Peticiones desde otro origen y falsificación de petición | Rechazo | NFR-SEG-08 |
| PS-46 | Paginación con tamaños extremos; listados sin filtro | Límite aplicado | NFR-SEG-08 |
| PS-47 | Ráfaga de peticiones al inicio de sesión y al enrolamiento | Limitación por origen | NFR-SEG-03 |
| PS-48 | Mensajes de error | Sin trazas, consultas ni rutas internas | NFR-USA-04 |

## 7. Dependencias y configuración

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-49 | Análisis de dependencias del servidor y de la aplicación web | Sin fallas conocidas altas o críticas | NFR-SEG-08 |
| PS-50 | Análisis estático del código | Sin hallazgos altos o críticos | NFR-SEG-08 |
| PS-51 | Instalación por defecto | Sin cuentas ni contraseñas por defecto; el asistente obliga a crear el administrador | NFR-SEG-01 |
| PS-52 | Cuenta de base de datos de la aplicación | Privilegios mínimos; sin permiso de cambio ni borrado sobre las tablas de solo inserción | `modelo-fisico.md` §6 |
| PS-53 | Puertos de la sucursal expuestos a internet | Ninguno. En una sucursal en servidor público (DEC-342): el 443 solo contesta a las IP o rangos permitidos y en el 80 no contestan ni la aplicación ni la API (SPEC-INS-001, CA-32) | `arquitectura-general.md` §4 |

## 8. Central y varias organizaciones (V1)

| ID | Prueba | Resultado esperado | Requisito |
|---|---|---|---|
| PS-54 | Usuario de una organización consulta datos de otra en el central | 404 | NFR-ESC-04 |
| PS-55 | Sucursal envía eventos con identificadores de otra organización | Rechazo y alerta | BR-SYN-005 |
| PS-56 | Liga pública de autorización de presupuesto: adivinación, reutilización, vencimiento | Rechazo | FR-TAL-021 |

## 9. Ejecución

| Momento | Qué corre |
|---|---|
| Cada cambio | Plantillas PS-09, PS-10, PS-16, PS-31; PS-36; PS-49; PS-50 |
| Diario | Todo lo automático |
| Antes de liberar una entrega | Todo, más una revisión manual de seguridad por alguien que no escribió el código |
| Antes de V1 | Revisión externa, por la exposición del central a internet. PROPUESTO; requiere presupuesto |

Criterio de aceptación: ningún hallazgo alto o crítico abierto (NFR-SEG-08).
