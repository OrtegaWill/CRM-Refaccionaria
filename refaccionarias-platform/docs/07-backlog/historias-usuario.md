# Historias de usuario — núcleo y módulos generales

Fase 4 — 2026-11-29 — Estado de aprobación: **aprobadas** las historias de la Etapa 1 (épicas EP-CORE-01, EP-CORE-02, EP-CORE-03 y EP-SYN-01), junto con sus especificaciones, el 2026-11-30 (DEC-060); **pendientes** las demás, hasta que se apruebe su especificación. Las historias generales de E2 que usa el taller (US-VEN-011, US-VEN-012, US-POS-007, US-TER-006, US-CAT-006, US-AUT-006, US-FIS-006, US-CRM-004 y US-REP-005) quedan aprobadas con su especificación (DEC-224, H-09); las notas de cada una están en SC-029 §D

Las historias del taller están en `historias-taller.md`.

## Cómo leer

Cada historia es una fila. Para no repetir lo que ya está escrito en la Fase 2, la historia **enlaza** en lugar de copiar:

| Elemento que pide el método | Dónde está |
|---|---|
| Identificador, épica, módulo | Columna ID y encabezado de la sección |
| Descripción, actor, objetivo | "Como… quiero… para…" |
| Precondiciones, flujo principal, alternativas, excepciones | Caso de uso de la columna UC (`02-requirements/casos-uso.md`) |
| Reglas de negocio | Columna Reglas |
| Criterios de aceptación | Columna Criterios: identificador `AC-…` de `02-requirements/criterios-aceptacion.md`, o el criterio escrito en la celda cuando es propio de la historia |
| Requisitos relacionados | Columna FR |
| Dependencias | Columna Dep. (otras historias) |
| Prioridad | Columna Pr.: M = debe, S = debería, C = podría, dentro de su entrega (`prioridades.md`) |
| Complejidad | Columna T.: puntos relativos 2, 3, 5 u 8. Una historia de 8 puntos se divide al planear la iteración |
| Casos de prueba | Cada `AC-X-nn` tiene su caso `CP-X-nn`; los adicionales se indican como `CP-…` (`09-testing/casos-prueba.md`) |

## Entrega 1

### EP-CORE-01 Organización, usuarios y acceso

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-CORE-001 | Como administrador de plataforma quiero dar de alta la organización, la empresa y la sucursal para poder empezar a operar | FR-CORE-001, 002, 003 | BR-CORE-001 | Dado un sistema recién instalado, cuando completo el asistente inicial, entonces existen organización, empresa, sucursal y un usuario administrador, y una sucursal suspendida rechaza operaciones nuevas. CP-CORE-50 | UC-CORE-01 | — | M | 5 |
| US-CORE-002 | Como administrador de empresa quiero crear, bloquear y desactivar usuarios para controlar quién entra | FR-CORE-004 | BR-CORE-010 | Dado un usuario bloqueado, cuando intenta iniciar sesión, entonces se rechaza y queda en bitácora. CP-CORE-51 | UC-CORE-02 | US-CORE-001 | M | 3 |
| US-CORE-003 | Como usuario quiero iniciar sesión y bloquear la pantalla con el candado para proteger mi trabajo (sin bloqueo por inactividad, DEC-092) | FR-CORE-005, 006 | BR-CORE-010 | Dados 5 intentos fallidos, cuando intento de nuevo, entonces la cuenta está bloqueada temporalmente. Dada la pantalla bloqueada o la sesión vencida, cuando vuelvo, entonces se pide mi contraseña y conservo lo capturado. CP-CORE-52, CP-CORE-53 | UC-CORE-03 | US-CORE-002 | M | 5 |
| US-CORE-004 | Como administrador de empresa quiero definir roles con permisos por operación y asignarlos por sucursal para que cada quien haga solo lo que le toca | FR-CORE-007, 008, 018 | BR-CORE-001, 002, 003 | AC-CORE-01, AC-CORE-02 | UC-CORE-02 | US-CORE-002 | M | 8 |

### EP-CORE-02 Autorizaciones, bitácora y configuración

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-CORE-005 | Como supervisor quiero autorizar con mis credenciales la excepción que solicita otro usuario para que la operación siga sin perder control | FR-CORE-009 | BR-CORE-004, 011 | AC-CORE-03, AC-CORE-04 | UC-CORE-04 | US-CORE-004 | M | 5 |
| US-CORE-006 | Como administrador quiero consultar quién hizo qué y cuándo para investigar cualquier irregularidad | FR-CORE-010 | BR-CORE-003, 012 | AC-CORE-05 | UC-CORE-05 | US-CORE-004 | M | 5 |
| US-CORE-007 | Como administrador quiero configurar parámetros y catálogos generales por empresa y sucursal para adaptar el sistema sin programar | FR-CORE-011, 012 | BR-CORE-013 | Dado un parámetro con valor en empresa y otro en sucursal, cuando se consulta desde esa sucursal, entonces rige el de la sucursal. CP-CORE-54. Dado un usuario sin alcance de organización, cuando cambia un valor de nivel organización, entonces se rechaza (DEC-204; pendiente de construir). CP-CORE-60 | UC-CORE-06 | US-CORE-001 | M | 5 |
| US-CORE-008 | Como administrador quiero definir series de folios por sucursal y tipo de documento para que cada documento tenga un folio único y consecutivo | FR-CORE-013 | BR-CORE-006 | AC-CORE-06 | UC-CORE-06 | US-CORE-001 | M | 3 |
| US-CORE-009 | Como administrador de plataforma quiero habilitar y deshabilitar módulos por sucursal para que cada empresa use solo lo que necesita | FR-CORE-014, 015 | BR-CORE-008 | AC-CORE-07, AC-CORE-08 | UC-CORE-07 | US-CORE-001 | M | 5 |

### EP-CORE-03 Servicios transversales

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-CORE-010 | Como usuario quiero adjuntar archivos a un registro para tener su evidencia a la mano | FR-CORE-016, FR-TER-010 | BR-CORE-005 | Dado un archivo de tipo no permitido, cuando lo adjunto, entonces se rechaza. Dado un archivo adjunto, entonces no puede sobrescribirse. CP-CORE-55 | UC-CORE-08 | US-CORE-004 | S | 3 |
| US-CORE-011 | Como sistema quiero identificar cada operación de forma global, reconocer peticiones repetidas y ejecutar tareas programadas para no duplicar ni olvidar | FR-CORE-021, 022 | BR-CORE-007 | AC-INV-05. Dada una tarea programada que falla, entonces queda registrada y se avisa al administrador. CP-CORE-56 | — | US-CORE-001 | M | 5 |
| US-CORE-012 | Como responsable de la instalación quiero respaldos automáticos y una restauración probada para recuperar la operación ante una falla | FR-CORE-023 | — | Dado un respaldo de ayer, cuando se restaura en un equipo limpio, entonces los saldos coinciden con sus movimientos y no hay folios duplicados. CP-CORE-57 | UC-CORE-09 | US-CORE-001 | M | 8 |

### EP-SYN-01 Terminales autorizadas

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-SYN-001 | Como administrador quiero enrolar una terminal con un código temporal, sin internet, para autorizar los equipos de la sucursal | FR-SYN-001, 002 | BR-SYN-002 | AC-SYN-02, AC-SYN-03 | UC-SYN-01 | US-CORE-001 | M | 5 |
| US-SYN-002 | Como administrador quiero que solo las terminales activas operen y poder bloquear una de inmediato para proteger el sistema ante robo o pérdida | FR-SYN-003, 004 | BR-SYN-001, 003 | AC-SYN-01. Dada una terminal de tipo bodega, cuando abre la caja, entonces se rechaza. CP-SYN-50 | UC-SYN-01 | US-SYN-001 | M | 5 |
| US-SYN-003 | Como cajero quiero ver si hay conexión con el servidor y con internet para saber qué puedo hacer | FR-SYN-005 | — | Dado el corte de internet, cuando pasan 10 segundos, entonces la terminal lo indica y la venta sigue disponible. CP-SYN-51 | — | US-SYN-002 | S | 2 |
| US-SYN-004 | Como sistema quiero dejar un evento por cada operación sincronizable para poder consolidar en el futuro sin reconstruir historia | FR-SYN-006 | BR-SYN-004 | Dada una venta que falla al confirmarse, entonces no existe su evento; dada una venta confirmada, entonces existe exactamente uno. CP-SYN-52 | — | US-CORE-011 | M | 3 |

### EP-TER-01 Clientes y proveedores

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-TER-001 | Como vendedor quiero registrar a un cliente o proveedor una sola vez, con aviso de posibles duplicados, para no tener fichas repetidas | FR-TER-001, 002, 005, 008, 013 | BR-TER-001, 003, 005 | AC-TER-01 | UC-TER-01 | US-CORE-004 | M | 5 |
| US-TER-002 | Como vendedor quiero registrar varios contactos y direcciones de un tercero para saber con quién hablar y a dónde entregar | FR-TER-003, 004 | — | Dado un tercero con dos contactos, cuando marco uno como principal, entonces solo uno queda como principal. CP-TER-50 | UC-TER-01 | US-TER-001 | M | 2 |
| US-TER-003 | Como administrativo quiero definir lista de precios, descuento con vigencia y condiciones de proveedor, y poder bloquear a un tercero, para aplicar la política comercial | FR-TER-006, 007, 011 | BR-TER-002, BR-VEN-005 | AC-VEN-02. Dado un tercero con ventas, cuando intento eliminarlo, entonces solo puedo inactivarlo. CP-TER-51 | UC-TER-02 | US-TER-001, US-CAT-004 | M | 3 |
| US-TER-004 | Como vendedor quiero ver en una pantalla todo lo que ha pasado con un cliente para atenderlo con contexto | FR-TER-009, FR-CRM-004 | BR-CRM-004 | Dado un cliente con cotizaciones, ventas y devoluciones, cuando abro su ficha, entonces las veo en orden cronológico; con un módulo deshabilitado su sección queda solo de lectura (confirmado, DEC-204; pendiente de construir). CP-TER-52 | UC-TER-04 | US-VEN-003 | S | 5 |
| US-TER-005 | Como vendedor quiero registrar la unidad de un cliente para buscar partes y, después, darle servicio | FR-TER-012, FR-AUT-011 | BR-TER-004 | Dada una unidad con un identificador ya registrado, cuando la capturo de nuevo, entonces se me muestra la existente. CP-TER-53 | UC-TER-05 | US-TER-001 | S | 3 |

### EP-CAT-01 Productos y servicios

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-CAT-001 | Como administrador quiero mantener productos y servicios con sus códigos, categorías, marcas y unidades para tener un catálogo ordenado | FR-CAT-001 a 005, 015 | BR-CAT-001, 004, 005 | Dado un código interno existente, cuando lo repito, entonces se rechaza. Dado un servicio, entonces no admite existencias. CP-CAT-50, CP-CAT-51 | UC-CAT-01 | US-CORE-004 | M | 5 |
| US-CAT-002 | Como implementador quiero importar productos y precios desde una hoja de cálculo para cargar el catálogo del cliente | FR-CAT-013 | BR-CAT-001 | AC-CAT-02 | UC-CAT-03 | US-CAT-001, US-CAT-004 | M | 5 |
| US-CAT-003 | Como vendedor quiero buscar por texto, código o código de barras y obtener resultados al instante para no hacer esperar al cliente | FR-CAT-016 | — | Dado un catálogo de 50 000 productos, cuando busco, entonces obtengo resultados en 1 segundo o menos (NFR-REN-01). CP-CAT-52 | UC-VEN-01 | US-CAT-001 | M | 5 |

### EP-CAT-02 Precios

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-CAT-004 | Como administrador quiero listas de precios por tipo de cliente, con impuestos y vigencia, para vender al precio correcto | FR-CAT-007, 008, 009 | BR-CAT-002, 006, 007 | AC-CAT-01 | UC-CAT-02 | US-CAT-001 | M | 8 |
| US-CAT-005 | Como administrador quiero definir el margen mínimo y consultar el historial de costos y precios para proteger la utilidad | FR-CAT-011, 014 | BR-VEN-006 | AC-VEN-03 | UC-CAT-02 | US-CAT-004 | S | 3 |

### EP-AUT-01 Catálogo automotriz y búsqueda

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-AUT-001 | Como implementador quiero importar el catálogo automotriz por versiones completas para cargarlo y actualizarlo sin dejarlo a medias | FR-AUT-001, 002, 003 | BR-AUT-005 | AC-AUT-04 | UC-AUT-02 | US-CAT-001 | M | 8 |
| US-AUT-002 | Como responsable del catálogo quiero registrar aplicaciones, vínculos con productos y referencias cruzadas para que la compatibilidad sea confiable | FR-AUT-004, 005, 006 | BR-AUT-001, 004, 007 | AC-AUT-02. Dada una aplicación sin revisar, entonces se muestra con la marca "verificar". CP-AUT-50 | UC-AUT-02 | US-AUT-001 | M | 8 |
| US-AUT-003 | Como vendedor quiero buscar por número de parte sin importar guiones, espacios ni mayúsculas para encontrar la pieza a la primera | FR-AUT-007, 008 | BR-AUT-003, 004 | AC-AUT-01. Dado un número con referencia cruzada, cuando lo busco, entonces aparecen sus equivalentes. CP-AUT-51 | UC-AUT-01 | US-AUT-002, US-CAT-003 | M | 5 |
| US-AUT-004 | Como vendedor quiero navegar por marca, modelo, año y motor hasta la parte para atender a quien no trae el número | FR-AUT-009 | BR-AUT-001, 002 | AC-AUT-03, AC-AUT-02 | UC-AUT-01 | US-AUT-002 | M | 5 |
| US-AUT-005 | Como vendedor quiero una ficha de la parte con aplicaciones, alternativas, existencia y precio para decidir y pasarla a venta o cotización | FR-AUT-010 | BR-AUT-006 | Dada una parte sin existencia, cuando abro su ficha, entonces veo alternativas con existencia y la opción de cotizar. CP-AUT-52 | UC-AUT-01 | US-AUT-003, US-INV-002 | M | 5 |

### EP-INV-01 Existencias y movimientos

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-INV-001 | Como administrador quiero definir almacenes y ubicaciones para saber dónde está cada cosa | FR-INV-001 | — | Dado un almacén con existencia, cuando intento inactivarlo, entonces se impide. CP-INV-50 | UC-INV-01 | US-CORE-001 | M | 3 |
| US-INV-002 | Como sistema quiero registrar cada entrada y salida como movimiento inmutable y mantener el saldo, sin duplicar, para que la existencia sea confiable | FR-INV-002, 003, 004, 017 | BR-INV-001, 002, 003, 009, 011 | AC-INV-01, AC-INV-02, AC-INV-05 | UC-INV-02 | US-INV-001, US-CAT-001, US-CORE-011 | M | 8 |
| US-INV-003 | Como implementador quiero capturar las existencias de apertura con un documento propio para iniciar con el inventario real | FR-INV-002, FR-CAT-013 | BR-INV-003 | Dada una carga de apertura, entonces cada producto tiene un movimiento de entrada de apertura con costo y el saldo coincide. CP-INV-51 | UC-INV-02 | US-INV-002 | M | 3 |
| US-INV-004 | Como sistema quiero reservar mercancía a nombre de la línea de un documento y liberarla al vencer para comprometer sin sacar | FR-INV-006, 007 | BR-INV-004, 010, 012 | AC-INV-03. Dada una reserva vencida, cuando corre la tarea, entonces queda liberada y registrada. CP-INV-52 | UC-INV-03 | US-INV-002 | M | 5 |
| US-INV-005 | Como almacenista quiero consultar el kardex de un producto, y que el sistema verifique los saldos cada día, para confiar en los números | FR-INV-005, 011 | BR-INV-002 | AC-INV-02 | UC-INV-02 | US-INV-002 | M | 3 |
| US-INV-006 | Como administrativo quiero costo promedio ponderado y valuación del inventario para conocer mi margen y el valor de mi almacén | FR-INV-012 | BR-INV-008 | AC-INV-09 | — | US-INV-002 | M | 5 |

### EP-INV-02 Control de inventario

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-INV-007 | Como supervisor quiero conteos ciegos con diferencias autorizadas por otra persona para detectar y corregir faltantes | FR-INV-009 | BR-INV-005 | AC-INV-07 | UC-INV-04 | US-INV-002, US-CORE-005 | M | 8 |
| US-INV-008 | Como almacenista quiero registrar mermas y ajustes con motivo y autorización para reflejar daños y pérdidas | FR-INV-010 | BR-INV-001, 005 | AC-INV-01 | UC-INV-04 | US-INV-002, US-CORE-005 | M | 3 |
| US-INV-009 | Como almacenista quiero traspasar mercancía entre almacenes de la sucursal con seguimiento para no perderla en el camino | FR-INV-013 | BR-INV-007 | AC-INV-08 | UC-INV-05 | US-INV-002 | S | 5 |
| US-INV-010 | Como comprador quiero mínimos y máximos, alertas y una sugerencia de resurtido para comprar a tiempo | FR-INV-008, 015, FR-COM-009 | — | Dado un producto cuyo disponible cruza el mínimo, entonces aparece en la sugerencia con la cantidad para llegar al máximo. CP-INV-53 | — | US-INV-002 | S | 5 |
| US-INV-011 | Como gerente quiero poder autorizar una salida sin existencia, solo si la sucursal lo permite, y ver los negativos pendientes para no detener una venta cuando la pieza está físicamente | FR-INV-014 | BR-INV-006 | AC-INV-06. Dado el parámetro encendido y una salida autorizada, cuando se registra la entrada, entonces el negativo desaparece de la lista. CP-INV-54 | UC-INV-06 | US-INV-002, US-CORE-005 | C | 5 |

### EP-COM-01 Compra directa

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-COM-001 | Como comprador quiero registrar el código y el costo de cada producto con cada proveedor y ver su historial para comprar mejor | FR-COM-001, 010 | BR-COM-005 | Dada una recepción, entonces el historial de costo del proveedor tiene un registro nuevo. CP-COM-50 | UC-COM-01 | US-TER-001, US-CAT-001 | S | 3 |
| US-COM-002 | Como almacenista quiero recibir contra la compra, total o parcialmente, para que entre a inventario lo que realmente llegó | FR-COM-002, 003 | BR-COM-002, 005, BR-INV-003 | AC-COM-01, AC-INV-09 | UC-COM-01 | US-INV-002, US-COM-001 | M | 8 |
| US-COM-003 | Como comprador quiero devolver mercancía al proveedor con referencia a su recepción para sacar del inventario lo incorrecto | FR-COM-004 | BR-COM-003 | Dada una recepción de 10 con 4 ya devueltas, cuando devuelvo 7, entonces se rechaza. CP-COM-51 | UC-COM-02 | US-COM-002 | S | 5 |

### EP-VEN-01 Venta de mostrador

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-VEN-001 | Como vendedor quiero que el sistema ponga el precio de la lista del cliente y el mayor descuento vigente para no calcular a mano ni equivocarme | FR-VEN-007, 019 | BR-VEN-004, 005 | AC-VEN-01, AC-VEN-02 | UC-VEN-01 | US-CAT-004, US-TER-003 | M | 5 |
| US-VEN-002 | Como vendedor quiero capturar una venta agregando partes, cantidades y cliente, y resolver los faltantes, para preparar el cobro | FR-POS-002, FR-VEN-004, 006 | BR-VEN-003, 007 | AC-VEN-07, AC-VEN-05 | UC-VEN-01 | US-VEN-001, US-INV-002 | M | 5 |
| US-VEN-003 | Como cajero quiero confirmar la venta de una sola vez —folio, pago e inventario— para que nunca quede a medias ni duplicada | FR-VEN-005 | BR-VEN-008, BR-INV-009 | AC-VEN-04, AC-INV-04, AC-INV-05 | UC-VEN-01 | US-VEN-002, US-POS-002, US-CORE-008 | M | 8 |
| US-VEN-004 | Como vendedor quiero pedir autorización cuando un descuento o precio excede mi límite para atender casos especiales con control | FR-VEN-008 | BR-VEN-005, 006 | AC-VEN-03, AC-CORE-03 | UC-VEN-03 | US-VEN-001, US-CORE-005 | M | 3 |
| US-VEN-005 | Como vendedor quiero dejar una venta en espera y recuperarla para atender a otro cliente mientras tanto | FR-POS-003 | — | Dada una venta en espera, entonces no tiene folio ni afecta existencias; al recuperarla conserva sus líneas. CP-VEN-50 | UC-VEN-01 | US-VEN-002 | S | 2 |
| US-VEN-006 | Como vendedor quiero vender a crédito a los clientes con línea disponible para atender a talleres y flotillas | FR-VEN-016 | BR-FIN-002 | AC-FIN-01 | UC-VEN-01 | US-VEN-003, US-FIN-001 | S | 3 |

### EP-VEN-02 Cotizaciones

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-VEN-007 | Como vendedor quiero cotizar con folio y vigencia, y que venza sola, para dar un precio firme al cliente | FR-VEN-001, 003 | BR-VEN-001, BR-AUT-008 | AC-CAT-01. Dada una cotización cuya vigencia terminó, cuando corre la tarea, entonces queda vencida. CP-VEN-51. Dada una búsqueda por vehículo, cuando cotizo una parte encontrada, entonces la cotización registra ese vehículo (DEC-204; pendiente de construir). CP-VEN-54 | UC-VEN-02 | US-VEN-001 | S | 5 |
| US-VEN-008 | Como vendedor quiero convertir la cotización en venta sin recapturar para cerrar rápido | FR-VEN-002 | BR-VEN-002 | AC-VEN-06 | UC-VEN-02 | US-VEN-007, US-VEN-003 | S | 3 |

### EP-VEN-03 Cancelaciones y devoluciones

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-VEN-009 | Como supervisor quiero autorizar la cancelación de una venta, con reversa de inventario y de pago, para corregir errores sin borrar | FR-VEN-009 | BR-VEN-009, BR-CORE-005 | AC-VEN-08 | UC-VEN-04 | US-VEN-003, US-CORE-005 | M | 5 |
| US-VEN-010 | Como cajero quiero registrar una devolución o un cambio por folio para atender al cliente y reingresar la mercancía | FR-VEN-010, FR-FIN-012 | BR-VEN-010, 013 | AC-VEN-09. Dada una devolución con saldo a favor, cuando el cliente compra de nuevo, entonces puede aplicarlo. CP-VEN-52 | UC-VEN-05 | US-VEN-003, US-CORE-005 | M | 8 |

US-VEN-010 está condicionada: la política fina de devoluciones es PENDIENTE (DP-20).

### EP-POS-01 Caja

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-POS-001 | Como cajero quiero abrir mi turno con un fondo inicial para empezar a cobrar | FR-POS-001 | BR-POS-001, 005 | AC-POS-01. Dada una caja con turno abierto, cuando otro usuario intenta abrirla, entonces se impide. CP-POS-50 | UC-POS-01 | US-SYN-002 | M | 3 |
| US-POS-002 | Como cajero quiero cobrar con una o varias formas de pago, con cambio y referencia, para cerrar la venta | FR-POS-004, 012 | BR-POS-002 | AC-POS-04 (antes AC-POS-03; DEC-194). Dado un total de 1,814.24 y un pago en efectivo de 2,000.00, entonces el cambio es 185.76. CP-POS-51 | UC-POS-02 | US-POS-001 | M | 5 |
| US-POS-003 | Como cajero quiero imprimir y reimprimir el comprobante para entregarlo al cliente | FR-POS-005, 010 | BR-VEN-007 | AC-VEN-05. Dada una reimpresión, entonces lleva la marca de copia. CP-POS-52 | UC-POS-02 | US-POS-002 | M | 5 |
| US-POS-004 | Como cajero quiero registrar retiros y entradas de efectivo con motivo para que mi caja cuadre | FR-POS-006 | — | Dado un retiro de 1,000.00, entonces el efectivo esperado del turno baja 1,000.00. CP-POS-53 | UC-POS-03 | US-POS-001 | M | 2 |
| US-POS-005 | Como cajero quiero hacer arqueos y el corte de mi turno, con diferencias registradas, para entregar cuentas claras | FR-POS-007, 008 | BR-POS-003, 004 | AC-POS-02. Dado un turno cerrado, cuando se reabre, entonces exige autorización y queda en bitácora. CP-POS-54 | UC-POS-03 | US-POS-002, US-POS-004 | M | 5 |
| US-POS-006 | Como cajero quiero atajos de teclado para vender sin soltar el teclado | FR-POS-009 | — | Dada una venta de contado de tres líneas, entonces se completa sin ratón (NFR-USA-01). CP-POS-55 | — | US-VEN-002 | S | 2 |

### EP-FIN-01 Crédito y cobranza

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-FIN-001 | Como administrativo quiero asignar límite y plazo de crédito y que el sistema bloquee al cliente vencido para controlar la cartera | FR-FIN-001, 002 | BR-FIN-001, 002 | AC-FIN-01, AC-FIN-02 | UC-FIN-01 | US-TER-001 | S | 5 |
| US-FIN-002 | Como cajero quiero registrar abonos y aplicarlos a documentos, y consultar el estado de cuenta, para cobrar lo vendido a crédito | FR-FIN-003, 004, 005, FR-POS-011 | BR-FIN-003, 004 | AC-FIN-03 | UC-FIN-02 | US-FIN-001, US-POS-002 | S | 5 |

### EP-FIS-01 Facturación

Toda la épica está bloqueada por la elección del PAC (DP-15) y requiere validación del contador antes de liberar.

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-FIS-001 | Como administrador quiero configurar el emisor, sus certificados y las claves fiscales de mis conceptos para poder facturar | FR-FIS-013, 002 | BR-FIS-005, BR-CORE-010 | Dado un certificado cargado, entonces no puede leerse desde ninguna pantalla ni aparece en respaldos sin cifrar. CP-FIS-50 | — | US-CAT-001 | M | 5 |
| US-FIS-002 | Como cajero quiero facturar una venta con los datos fiscales del cliente y entregarle PDF y XML para cumplir con su solicitud | FR-FIS-001, 003, 004 | BR-FIS-002 | AC-FIS-01. Dado un rechazo del PAC por datos, entonces veo el motivo y la venta no cambia. CP-FIS-51 | UC-FIS-01 | US-FIS-001, US-VEN-003 | M | 8 |
| US-FIS-003 | Como cajero quiero que la factura se encole si no hay internet y se timbre sola después para no detener la venta | FR-FIS-008 | BR-FIS-004 | AC-FIS-03 | UC-FIS-01 | US-FIS-002 | M | 5 |
| US-FIS-004 | Como administrativo quiero emitir la factura global del periodo para amparar las ventas sin factura individual | FR-FIS-005 | BR-FIS-001 | AC-FIS-02. Dada una venta incluida en una global, cuando se pide su factura individual, entonces se impide. CP-FIS-52 | UC-FIS-02 | US-FIS-002 | M | 5 |
| US-FIS-005 | Como administrativo quiero emitir notas de crédito por devoluciones y cancelar comprobantes con motivo para mantener lo fiscal al día | FR-FIS-006, 007 | BR-FIS-003 | Dada la devolución de una venta facturada, entonces existe un comprobante de egreso relacionado con la factura. CP-FIS-53 | UC-FIS-03 | US-FIS-002, US-VEN-010 | M | 5 |

### EP-CRM-01 Seguimiento

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-CRM-001 | Como vendedor quiero registrar lo que hablé con un cliente para que quede en su historial | FR-CRM-001 | BR-CRM-002 | AC-CRM-03 | UC-CRM-01 | US-TER-001 | S | 2 |
| US-CRM-002 | Como vendedor quiero crear tareas con fecha y recibir el recordatorio para no olvidar un compromiso | FR-CRM-002, 003 | BR-CRM-002 | AC-CRM-01. Dada una tarea que vence hoy, cuando abro la aplicación, entonces la veo en mis pendientes. CP-CRM-50 | UC-CRM-01 | US-CRM-001 | S | 3 |
| US-CRM-003 | Como vendedor quiero la lista de mis cotizaciones abiertas y por vencer para darles seguimiento | FR-CRM-005, 014 | BR-CRM-003 | AC-CRM-02 | UC-CRM-02 | US-VEN-007, US-CRM-002 | S | 3 |

### EP-REP-01 Reportes operativos

| ID | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|
| US-REP-001 | Como gerente quiero reportes de ventas por periodo, caja, vendedor, producto y marca, exportables, para saber cómo va el negocio | FR-REP-001, 006, 012 | BR-REP-001 | Dado un conjunto de ventas conocido, entonces los totales del reporte coinciden con la suma de los documentos confirmados menos devoluciones. CP-REP-50 | UC-REP-01 | US-VEN-003 | M | 5 |
| US-REP-002 | Como gerente quiero reportes de existencias, valuación, por agotarse y sin rotación para cuidar el inventario | FR-REP-002 | BR-REP-001 | Dado el inventario de prueba, entonces la valuación es la suma de existencia por costo promedio. CP-REP-51 | UC-REP-01 | US-INV-006 | M | 5 |
| US-REP-003 | Como gerente quiero reportes de cortes, diferencias de caja y cartera para controlar el dinero | FR-REP-003, 004 | BR-REP-001 | Dado un turno con diferencia, entonces aparece en el reporte con su autorizador. CP-REP-52 | UC-REP-01 | US-POS-005, US-FIN-002 | S | 3 |
| US-REP-004 | Como dueño quiero ver márgenes por producto, marca y línea, y las ventas autorizadas bajo margen, para cuidar la utilidad | FR-REP-005 | BR-REP-001 | Dado un usuario sin permiso de costos, cuando abre el reporte, entonces no ve costo ni margen. CP-REP-53 | UC-REP-01 | US-REP-001, US-INV-006 | S | 3 |

## Entrega 2 — historias generales que el taller necesita

| ID | Épica | Historia | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|---|
| US-TER-006 | EP-TER-02 | Como asesor quiero registrar el cambio de propietario de una unidad sin perder su historial para atender bien al nuevo dueño | FR-TER-012 | BR-TER-004 | AC-TER-02 | UC-TER-05 | US-TER-005 | S | 2 |
| US-CAT-006 | EP-CAT-01 | Como administrador quiero registrar conceptos comerciales como el cargo por diagnóstico para poder cobrarlos | FR-CAT-017 | BR-CAT-005 | Dado un concepto comercial, entonces puede venderse y no genera movimiento de inventario. CP-CAT-53 | UC-CAT-01 | US-CAT-001 | S | 2 |
| US-AUT-006 | EP-AUT-01 | Como asesor quiero registrar unidades pesadas y maquinaria, sin placa o sin número de serie, medidas por horas o kilómetros, para atender lo que realmente llega al taller | FR-AUT-012 | — | Dada una unidad sin placa ni serie, entonces se registra con identificador interno. CP-AUT-53. **Pendiente de validar con el cliente (DP-08)** | UC-TER-05 | US-TER-005 | M | 5 |
| US-VEN-011 | EP-VEN-04 | Como cajero quiero recibir un anticipo ligado a un cliente y a su documento de origen, aplicarlo o devolverlo, para manejar el dinero adelantado sin registrarlo como venta | FR-VEN-013, FR-FIN-011 | BR-VEN-012 | Dado un anticipo de 500.00 aplicado a un documento de 1,200.00, entonces queda por cobrar 700.00 y el saldo del anticipo es 0.00. Aplicar más que el saldo se rechaza. CP-VEN-53 | UC-VEN-07 | US-POS-002 | M | 5 |
| US-VEN-012 | EP-VEN-04 | Como sistema quiero crear documentos de venta a partir de otro módulo, con referencia de origen y líneas ya surtidas, para cobrar sin recapturar ni mover inventario dos veces | FR-VEN-014, 015 | BR-VEN-011 | AC-VEN-10 | UC-TAL-09 | US-VEN-003 | M | 5 |
| US-POS-007 | EP-POS-01 | Como cajero quiero cobrar el documento de una orden de servicio desde mi lista de pendientes para no recapturar nada | FR-POS-011 | BR-TAL-010 | AC-TAL-10 | UC-POS-02 | US-VEN-012, US-POS-002 | M | 3 |
| US-FIS-006 | EP-FIS-01 | Como asesor quiero facturar el documento de una orden con su mano de obra y sus refacciones para entregar la factura con la unidad | FR-FIS-011 | BR-FIS-002 | AC-FIS-01 aplicado a un documento con origen en una orden. CP-FIS-54 | UC-FIS-01 | US-FIS-002, US-VEN-012 | S | 3 |
| US-CRM-004 | EP-CRM-01 | Como asesor quiero la lista de presupuestos no autorizados y de trabajos recomendados para dar seguimiento y recuperar ventas | FR-CRM-006 | — | Dado un presupuesto rechazado, entonces aparece en mi lista de seguimiento y puedo crear una tarea. CP-CRM-51 | UC-CRM-02 | US-CRM-002, US-TAL-009 | S | 3 |
| US-REP-005 | EP-REP-01 | Como jefe de taller quiero los indicadores básicos del taller para saber cómo vamos | FR-REP-007, FR-TAL-050 | BR-REP-001 | Dado un conjunto de órdenes conocido, entonces los indicadores 1, 2, 10 y 12 de la ficha del taller dan los valores esperados. CP-REP-54 | UC-REP-01 | US-TAL-020 | S | 5 |

## Primera versión comercial y posteriores

Estas historias se enuncian para dimensionar y ordenar. Se detallarán con criterios completos antes de entrar a una iteración (Definition of Ready).

| ID | Épica | Historia | FR | Entrega | T. |
|---|---|---|---|---|---|
| US-CORE-013 | EP-CORE-03 | Como usuario quiero una bandeja de avisos para enterarme de lo que requiere mi atención. Criterio: dado un aviso dirigido a un rol, entonces lo ven solo los usuarios con ese rol en esa sucursal (CP-CORE-58). Movida de E2 (DEC-209, D17; SC-025) | FR-CORE-017 | V1 | 3 |
| US-SYN-010 | EP-SYN-02 | Como sistema quiero enviar los eventos pendientes al central sin duplicar | FR-SYN-007, 008 | V1 | 8 |
| US-SYN-011 | EP-SYN-02 | Como administrador quiero resolver los eventos en revisión con auditoría | FR-SYN-009 | V1 | 5 |
| US-SYN-012 | EP-SYN-02 | Como sistema quiero recibir catálogo y configuración por versión completa | FR-SYN-010, 011, FR-CORE-020 | V1 | 8 |
| US-SYN-013 | EP-SYN-02 | Como administrador quiero ver el estado de cada sucursal | FR-SYN-012 | V1 | 5 |
| US-SYN-014 | EP-SYN-02 | Como administrador quiero una consola central para administrar empresas y sucursales | FR-SYN-015, FR-CORE-019 | V1 | 8 |
| US-TER-010 | EP-TER-01 | Como administrativo quiero fusionar terceros duplicados | FR-TER-008 | V1 | 5 |
| US-INV-020 | EP-INV-02 | Como almacenista quiero traspasar entre sucursales | FR-INV-013 | V1 | 8 |
| US-INV-021 | EP-INV-01 | Como vendedor quiero ver la existencia de otras sucursales | FR-INV-016 | V1 | 5 |
| US-COM-010 | EP-COM-02 | Como almacenista o gerente quiero solicitar compras con una requisición y ver en qué va. Criterios: AC-V1B-01, 02 (SC-030) | FR-COM-006 | V1 | 3 |
| US-COM-011 | EP-COM-02 | Como comprador quiero registrar y comparar cotizaciones de proveedores por costo y plazo. Criterio: AC-V1B-03 (SC-030) | FR-COM-007 | V1 | 5 |
| US-COM-012 | EP-COM-02 | Como comprador quiero órdenes de compra con autorización según el monto de mi rol. Criterios: AC-V1B-04, 05, 06 (SC-030) | FR-COM-008 | V1 | 5 |
| US-COM-013 | EP-COM-02 | Como comprador quiero distribuir fletes en el costo y comprar para la bodega central | FR-COM-005, 011 | V1 | 5 |
| US-COM-014 | EP-COM-02 | Como comprador quiero comprar una pieza para un pedido o una orden concretos | FR-COM-013 | V1 | 5 |
| US-COM-015 | EP-COM-02 | Como comprador quiero un margen sugerido por proveedor e importar sus listas de precios (DEC-194, SC-017) | FR-COM-010 | V1 | — |
| US-COM-016 | EP-COM-02 | Como comprador quiero enviar la orden y que el almacén reciba contra ella (SC-030). Criterios: AC-V1B-07, 08 | FR-COM-008, 003 | V1 | 3 |
| US-COM-017 | EP-COM-02 | Como administrativo quiero capturar la factura o nota de crédito del proveedor contra lo recibido o devuelto (SC-030). Criterios: AC-V1B-09, 10 | FR-FIN-007, 008 | V1 | 5 |
| US-VEN-020 | EP-VEN-04 | Como vendedor quiero levantar pedidos con fecha prometida y surtido parcial | FR-VEN-011 | V1 | 8 |
| US-VEN-021 | EP-VEN-04 | Como vendedor quiero apartar mercancía con vigencia | FR-VEN-012 | V1 | 5 |
| US-VEN-022 | EP-VEN-01 | Como administrador quiero descuentos por producto, categoría, volumen y promoción | FR-VEN-019, FR-CAT-012 | V1 | 5 |
| US-FIN-010 | EP-FIN-01 | Como administrativo quiero antigüedad de saldos y registro de gestiones de cobranza | FR-FIN-005, 006 | V1 | 5 |
| US-FIN-011 | EP-FIN-02 | Como administrativo quiero controlar documentos por pagar y pagos a proveedores. Dividida en US-FIN-011a, b y c (SC-030) | FR-FIN-007, 008 | V1 | — |
| US-FIN-011a | EP-FIN-02 | Como administrativo quiero ver lo que debo a cada proveedor, con vencimiento y fecha programada (SC-030). Criterios: AC-V1B-11, 12 | FR-FIN-007 | V1 | 3 |
| US-FIN-011b | EP-FIN-02 | Como administrativo quiero registrar pagos a proveedores y aplicarlos a documentos (SC-030). Criterios: AC-V1B-13, 14, 15 | FR-FIN-008 | V1 | 5 |
| US-FIN-011c | EP-FIN-02 | Como administrativo quiero aplicar el saldo a favor de una devolución y ver el estado de cuenta del proveedor (SC-030). Criterio: AC-V1B-16, 17 | FR-FIN-008 | V1 | 3 |
| US-FIN-013 | EP-FIN-02 | Como administrativo quiero cargar los saldos iniciales con proveedores (SC-030). Criterio: AC-V1B-18 | FR-FIN-007 | V1 | 3 |
| US-FIN-012 | EP-FIN-02 | Como administrativo quiero registrar tesorería y conciliar cortes y pagos | FR-FIN-009, 010 | V1 | 8 |
| US-FIS-010 | EP-FIS-01 | Como cliente quiero solicitar mi factura con el código del comprobante | FR-FIS-009 | V1 | 5 |
| US-FIS-011 | EP-FIS-01 | Como administrativo quiero emitir complementos de pago | FR-FIS-010 | V1 | 5 |
| US-CRM-010 | EP-CRM-02 | Como vendedor quiero registrar prospectos y convertirlos en clientes | FR-CRM-008, 009 | V1 | 5 |
| US-CRM-011 | EP-CRM-02 | Como vendedor quiero administrar oportunidades en un embudo | FR-CRM-010, 011 | V1 | 8 |
| US-CRM-012 | EP-CRM-02 | Como gerente quiero segmentar clientes y ver indicadores comerciales | FR-CRM-012, 014, FR-REP-008 | V1 | 5 |
| US-CRM-013 | EP-CRM-02 | Como asesor quiero recordatorios de próximo servicio | FR-CRM-007 | V1 | 3 |
| US-REP-010 | EP-REP-02 | Como dueño quiero reportes consolidados y un tablero ejecutivo | FR-REP-009, 011 | V1 | 8 |
| US-CAT-010 | EP-CAT-01 | Como administrador quiero atributos configurables por categoría | FR-CAT-006, 002 | V1 | 5 |
| US-CAT-011 | EP-CAT-02 | Como gerente quiero precios por sucursal dentro de la política. Dividida en US-CAT-011a y 011b (SC-036; SPEC-CAT-002, Aprobada, DEC-243) | FR-CAT-010 | V2 | — |
| US-CAT-011a | EP-CAT-02 | Como administrador quiero fijar los límites de precio por sucursal de cada lista. Criterio: AC-V2-01 (SPEC-CAT-002 Anexo A) | FR-CAT-010; BR-CAT-003 | V2 | 2 |
| US-CAT-011b | EP-CAT-02 | Como gerente quiero poner un precio de mi sucursal dentro de esos límites y que se use en ventas nuevas. Criterios: AC-V2-02 a 06. Depende de 011a | FR-CAT-010; BR-CAT-002, 003 | V2 | 3 |
| US-VEN-030 | EP-VEN-01 | Como vendedor quiero registrar la unidad en cada consumo de una flotilla y facturar consolidado. Dividida en US-VEN-030a y 030b (SC-036; SPEC-VEN-004, Aprobada, DEC-243) | FR-VEN-017, FR-FIS-012 | V2 | — |
| US-VEN-030a | EP-VEN-01 | Como vendedor quiero registrar la unidad del cliente en cada venta cuando el cliente lo exige. Criterios: AC-V2-07 a 10 | FR-VEN-017; BR-VEN-014 | V2 | 5 |
| US-VEN-030b | EP-VEN-01 | Como administrativo quiero una factura por varios consumos del mismo cliente. Criterios: AC-V2-11 a 13. Depende de 030a y del proveedor de timbrado; solo contra el simulador (DEC-243, punto 12) | FR-FIS-012; BR-FIS-002 | V2 | 3 |
| US-INV-030 | EP-INV-01 | Como almacenista quiero controlar lotes y series donde aplique | FR-INV-018 | V2 | 8 |
| US-SYN-020 | EP-SYN-02 | Como cajero quiero seguir cobrando de contado contra el central si cae el servidor de la sucursal (reformulada: modo emergencia, ADR-015; ya no es el nivel 2 de FR-SYN-013; SC-036). Criterios: AC-V2-30 a 33. Depende de V1-a operando | FR-SYN-014 | V2 | 8 |
| US-SYN-021 | EP-SYN-02 | Como gerente quiero abrir y cerrar la emergencia de mi sucursal desde el portal con segundo factor. Criterios: AC-V2-34, 35. Depende de US-SYN-020 (SPEC-SYN-005 Anexo A; estimación del borrador) | FR-SYN-014 | V2 | 3 (est.) |
| US-SYN-022 | EP-SYN-02 | Como administrador quiero que al volver el servidor todo lo vendido en emergencia quede en la sucursal sin duplicar. Criterios: AC-V2-36, 37. Depende de US-SYN-020 (estimación del borrador) | FR-SYN-014 | V2 | 5 (est.) |
| US-SYN-023 | EP-SYN-02 | Como cajero quiero que la aplicación abra aunque el servidor de la sucursal no responda. Criterio: AC-V2-30 (estimación del borrador) | FR-SYN-014 | V2 | 2 (est.) |
| US-COM-020 | EP-COM-02 | Como comprador quiero evaluar el cumplimiento de mis proveedores | FR-COM-012 | V2 | 3 |
