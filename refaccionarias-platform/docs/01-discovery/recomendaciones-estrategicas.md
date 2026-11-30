# Recomendaciones estratégicas

Fase 1 — 2026-11-29 — Estado: PROPUESTO

## 1. Recomendación principal

**Construir la plataforma a través de la refaccionaria, no antes que ella.** El núcleo se obtiene separando con disciplina lo que ya está definido —no inventando capacidades genéricas— y se valida con un cliente real que ya tiene compromiso firmado. La secuencia recomendada es:

1. Un solo diseño (arquitectura, modelo conceptual, reglas de integración del taller) aprobado antes del primer código.
2. Entrega 1: flujo comercial de refaccionaria en una sucursal.
3. Entrega 2: taller.
4. Primera versión comercial: varias sucursales, sincronización, CRM comercial, compras y finanzas completas.

## 2. Estrategia en dos dimensiones

| Dimensión | Entrega 1 | Entrega 2 | Primera versión comercial |
|---|---|---|---|
| **Capacidades transversales** | Organización, seguridad, autorizaciones, bitácora, folios, archivos, registro de módulos, dispositivos con enrolamiento local, identificador global y outbox (envío apagado) | Notificaciones, roles de taller, firma y evidencia fotográfica | Sincronización, consola central, licenciamiento, configuración versionada |
| **Escenario vertical** | Catálogo y compatibilidad, inventario, compra directa, cotización, venta, caja, crédito básico, CFDI | Órdenes de servicio de extremo a extremo, con reserva y consumo de inventario y cobro sin duplicados | Agenda con capacidad, garantías con reclamación, red de sucursales, indicadores |

Regla para decidir si algo va al núcleo: solo si al menos dos módulos lo usan **y** no menciona productos, vehículos ni órdenes. En caso de duda, se queda en el módulo y se promueve después.

## 3. Recomendaciones por tema

| # | Recomendación | Motivo | Relacionado |
|---|---|---|---|
| 1 | Resolver primero el encaje con el compromiso comercial y adoptar ingeniería por módulos | Es el riesgo más alto y el único que puede detener el proyecto | DP-01, R-01 |
| 2 | Reunir los documentos faltantes antes de la Fase 2 | Evita reescribir requisitos que ya existen y contradecir lo pactado | DP-06, R-03 |
| 3 | Unificar el stack: ASP.NET Core y Angular también en el central | Una sola implementación de las reglas de negocio | DP-03, R-10 |
| 4 | Sacar el modo emergencia del MVP y sustituirlo por respaldo frecuente y restauración probada | Es la función con más riesgo de corromper datos | DP-05, R-11 |
| 5 | Incluir desde la primera migración identificadores globales, origen de la operación y outbox | Es barato al inicio y carísimo después | R-18 |
| 6 | Diseñar el taller completo ahora y construirlo después | Sus necesidades condicionan inventario (reservas por documento), ventas (líneas sin movimiento, anticipos) y catálogo (servicios) | DP-02, C-22 |
| 7 | Aceptar el esquema de tres objetos separados para el taller: orden, consumo y documento comercial | Elimina el doble descuento y el doble cobro | DP-18, DP-19 |
| 8 | Tratar clientes y proveedores como una entidad común con roles, a nivel empresa | Evita duplicados entre ventas, compras, CRM y taller | DP-22 |
| 9 | Introducir un nivel de organización por encima de la empresa | Permite grupos con varias razones sociales y la venta a más clientes | DP-07 |
| 10 | Fijar la profundidad del CRM por entregas | Sin esa decisión se queda en una pantalla de notas | DP-09 |
| 11 | Recuperar compras, cuentas por pagar, tesorería y pedidos de D-01 | D-02 los dejó sin módulo sin descartarlos | C-15, R-32 |
| 12 | Validar el modelo vehicular y el flujo de taller contra la operación real de Juquilita | El cliente es de suspensión y vehículo pesado, no de autos ligeros | DP-08, R-33 |
| 13 | Mantener el registro de decisiones como única fuente y dejar de anotar decisiones dentro de los documentos de requisitos | Hoy hay decisiones sin fecha ni autor | R-06 |
| 14 | Conservar la estrategia de 4 agentes para la construcción, alimentada por especificaciones aprobadas | El método es bueno; le falta la entrada formal que da el SDD | DP-32 |
| 15 | Limpiar el repositorio y guardar el prompt maestro como documento de gobierno | Trazabilidad | DP-33 |

## 4. Qué no hacer

- No detener la Entrega 1 para "terminar el núcleo".
- No construir metamodelos genéricos (entidades y atributos dinámicos universales) en nombre de la reutilización.
- No prometer al cliente continuidad ante la caída del servidor local.
- No especificar el módulo fiscal sin PAC elegido ni validación del contador.
- No empezar el CRM ni el taller por las pantallas.

## 5. Siguiente paso si se aprueba la Fase 1

La Fase 2 comenzaría con, en este orden: actores y matriz de permisos; reglas de negocio reasignadas por módulo (RN → BR); requisitos funcionales de CORE, TER, CAT y AUT (lo que corresponde a las olas P0 y P1); requisitos no funcionales con métricas; y, en paralelo, el levantamiento del taller con las preguntas de `analisis-taller.md` §9.
