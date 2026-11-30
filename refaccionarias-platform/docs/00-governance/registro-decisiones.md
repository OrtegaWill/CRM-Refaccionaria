# Registro de decisiones

Versión 0.1 — 2026-11-29

Este registro contiene las decisiones **recuperadas de las fuentes** durante la Fase 1. Ninguna fue tomada por el equipo de análisis. Las decisiones nuevas se agregarán aquí cuando el dueño del producto resuelva las DP de `01-discovery/decisiones-pendientes.md`.

Estados: ver `estandares-documentacion.md`.

## 1. Producto y alcance

| ID | Decisión | Fuente | Estado | Nota |
|---|---|---|---|---|
| DEC-030 | El producto es una plataforma ERP + CRM modular con núcleo independiente del giro; la refaccionaria con taller es el primer escenario | D-15 §2 | CONFIRMADO (directriz del dueño, 2026-11-29) | Reemplaza la definición anterior "sistema integral para refaccionarias" como producto principal. No reemplaza sus funcionalidades |
| DEC-015 | MVP = 1 sucursal: catálogo + POS + inventario + CFDI; criterio de salida: 2 semanas vendiendo, facturando y cuadrando inventario solo con el sistema | D-02 §10, D-04, D-03 §2 | CONTRADICTORIO con D-15 §8 | Ver C-06, DP-02 |
| DEC-016 | El taller (M-19 a M-21) es "Posterior — Fase 2 taller", ola P4, "central para el cliente" | D-02 §2, §14.5 | CONTRADICTORIO con D-15 §3.3 | Ver C-06, DP-02 |
| DEC-026 | Nómina y recursos humanos se incluyen en el producto, fuera de la primera versión (ola P6) | D-01 §1, D-02 §6, §9, §10 | CONFIRMADO en fuentes previas; ausente en D-15 | Ver DP-17 |
| DEC-025 | Venta a bordo / reparto (punto 1 de la comparación SIRE) queda fuera | D-02 §6 | DESCARTADO | |
| DEC-031 | Fuera del MVP: tienda en línea, IA por foto o voz, contabilidad completa, app nativa, Mini Rack | D-04 | CONFIRMADO | |
| DEC-022 | El proyecto con Juquilita se paga por fase contra aceptación humana: 50 % anticipo, 20 % Fase 1, 20 % Fase 2, 10 % Fase 3; total $173,884 con IVA | D-03 §6, D-13 | CONFIRMADO (fuente indirecta; la propuesta X-04 no está en el repositorio) | Condiciona DP-01 |

## 2. Arquitectura

| ID | Decisión | Fuente | Estado | Nota |
|---|---|---|---|---|
| DEC-001 | Local-first: API y base de datos por sucursal; las cajas solo hablan con la API local | D-01 §3, D-04, D-15 §4 | CONFIRMADO | |
| DEC-002 | Sucursal: Angular (PWA) + ASP.NET Core Web API + base relacional local | D-01 §4.1, D-04, D-15 §4 | CONFIRMADO el stack; motor de base de datos CONTRADICTORIO | Ver C-02 |
| DEC-003 | Portal administrativo central en Laravel (+ Inertia + Vue 3) en hosting compartido | D-01 §4 ("acordada"), D-02 §7 | CONTRADICTORIO / PENDIENTE | D-15 no menciona Laravel. Ver C-01, DP-03 |
| DEC-004 | Sincronización por eventos con Outbox/Inbox, idempotente; prohibida la replicación bidireccional de tablas como mecanismo principal | D-01 §10, D-02 §7.8 | CONFIRMADO | |
| DEC-006 | Modelo multi-empresa y multi-sucursal desde el día 1; `EmpresaId` y `SucursalId` en tablas de operación; el API toma la sucursal del token | D-02 §12, D-05 §1 | CONFIRMADO, con inconsistencia interna | Ver C-28, DP-07, DP-22 |
| DEC-029 | Global: catálogo OEM y taxonomía vehicular. Por empresa: catálogo comercial, precios, clientes, proveedores, razón social. Por sucursal: stock, ventas, cajas, parámetros, folios | D-02 §12.3 | CONFIRMADO | |
| DEC-007 | Terminales autorizadas: token por dispositivo además del JWT del usuario; enrolamiento con código de 8 dígitos y 15 minutos | D-02 §13 | CONFIRMADO, con dependencia no resuelta | Ver C-17 |
| DEC-027 | Modo emergencia: terminales operan contra el servidor central si cae el servidor local | D-01 §4.2, D-02 §13.5 | CONTRADICTORIO | Ver C-05, DP-05 |
| DEC-024 | Monolito modular como primera alternativa; sin microservicios innecesarios | D-15 §4 | PROPUESTO (a evaluar en Fase 3) | Compatible con D-01 §3 principio 10 |

## 3. Reglas de negocio ya decididas

| ID | Decisión | Fuente | Estado |
|---|---|---|---|
| DEC-005 | Inventario append-only; la existencia es saldo calculado, nunca campo editable (RN-13, RN-14) | D-01 §7.5, D-02 §3.7, D-04 | CONFIRMADO |
| DEC-020 | Las operaciones comerciales confirmadas no se borran; se corrigen con cancelación, devolución o movimiento compensatorio | D-01 §3 | CONFIRMADO |
| DEC-017 | Parte OEM ≠ parte comercial; compatibilidad solo por tabla de aplicaciones (RN-01, RN-04) | D-04, D-06 | CONFIRMADO |
| DEC-008 | Descuentos no acumulables: un descuento por línea, se aplica el mayor porcentaje (decidido 2026-11-25) | D-02 §3.6, D-05 §4 | CONFIRMADO |
| DEC-019 | Listas de precios por tipo de cliente; cambios solo afectan ventas nuevas; cada venta guarda snapshot (RN-25) | D-02 §3.9, D-05 §5 | CONFIRMADO |
| DEC-018 | CFDI: un folio se factura una sola vez; sin datos fiscales válidos la venta va a factura global; devolución facturada genera nota de crédito (RN-17, RN-18) | D-07 | CONFIRMADO |
| DEC-028 | Mano de obra de taller: de catálogo o libre; precio bajo el mínimo exige autorización; el mismo servicio dos veces son dos líneas | D-02 §5.1, D-05 §7 | CONFIRMADO |
| DEC-009 | Las compras entran a la bodega central; las sucursales reciben por traspaso; el POS vende solo de su stock local (decidido 2026-11-25/26, posterior al MVP) | D-05 §6 | CONFIRMADO (fuente única) |
| DEC-011 | Política de crédito: compartido por empresa | D-01 §16 | CONFIRMADO (fuente única, anotación en línea sin fecha) |
| DEC-012 | Política de devoluciones y garantías: 2 semanas | D-01 §16 | CONFIRMADO (fuente única; alcance impreciso, ver DP-20) |
| DEC-010 | Método de costeo: promedio ponderado | D-01 §16 | CONTRADICTORIO (ver C-09) |
| DEC-013 | Venta en negativo permitida mediante parámetro de configuración cuando se confirma la existencia física | D-01 §16 | CONTRADICTORIO (ver C-03) |
| DEC-014 | Fuente inicial del catálogo y compatibilidad: inventario local | D-01 §16 | CONTRADICTORIO parcial (ver C-19) |

## 4. Método de trabajo

| ID | Decisión | Fuente | Estado | Nota |
|---|---|---|---|---|
| DEC-021 | Estrategia de 4 agentes (coordinador, programador, revisor, aprobador); la aceptación final es humana | D-03, D-04, D-08–D-11 | CONFIRMADO | Debe integrarse con el flujo SDD en la Fase 5 (DP-32) |
| DEC-023 | Reparto anterior planner / developer / reviewer / explorer | D-04 encabezado | OBSOLETO | Reemplazado el 2026-11-25 |
| DEC-032 | No se programa antes de aprobar el plan y las especificaciones | D-03 §2, D-15 §7 | CONFIRMADO | |

## 5. Aprobación de la Fase 1 y supuestos de trabajo (2026-11-29)

El dueño del producto aprobó la Fase 1 e instruyó continuar con las Fases 2 a 5 hasta completar el expediente. **No respondió las decisiones pendientes una por una.** Para no detener el trabajo, cada recomendación de `01-discovery/decisiones-pendientes.md` se adopta como **supuesto de trabajo**: su estado es PROPUESTO, no CONFIRMADO, y todo lo que dependa de él hereda ese estado. Si el dueño corrige un supuesto, el cambio se tramita con el proceso de `10-sdd/control-cambios.md` y la columna "Qué se revisa" indica el alcance del ajuste.

| ID | Decisión o supuesto | Origen | Estado | Qué se revisa si cambia |
|---|---|---|---|---|
| DEC-033 | La Fase 1 queda aprobada | Dueño del producto, 2026-11-29 | CONFIRMADO | — |
| DEC-034 | Las Fases 2 a 5 se elaboran de corrido, sin detenerse a pedir aprobación entre fases; la aprobación se pide al final sobre el expediente completo | Dueño del producto, 2026-11-29 | CONFIRMADO | — |
| DEC-035 | La ingeniería se hace por módulos y por entregas, conservando el alcance pactado con el cliente de validación; arquitectura y modelo conceptual se aprueban completos antes del primer código | DP-01, opción (b) | CONFIRMADO (DEC-058) | Roadmap y plan de pruebas |
| DEC-036 | Dos entregas con un solo diseño: Entrega 1 (E1) flujo comercial en una sucursal; Entrega 2 (E2) taller. Después, primera versión comercial (V1) | DP-02, opción (b) | CONFIRMADO (DEC-058) | Prioridades de todos los requisitos TAL y de sus dependencias |
| DEC-037 | Un solo stack: ASP.NET Core y Angular también en los servicios centrales; no se usa Laravel | DP-03, opción (b) | CONFIRMADO (DEC-058) | ADR-002, arquitectura de sincronización y consola central |
| DEC-038 | Operación sin conexión comprometida: nivel 1 (sin internet, con red local y servidor de sucursal) desde E1. Nivel 2 en V2. Modo emergencia fuera del producto comprometido | DP-05 | CONFIRMADO (DEC-058) | NFR de operación offline, FR-SYN-013 y FR-SYN-014 |
| DEC-039 | Los documentos faltantes (X-01 a X-07) no fueron aportados. Se trabaja con sus resúmenes; el texto literal de las reglas RN-01 a RN-28 queda sin verificar contra el FRD | DP-06 | PENDIENTE | Reglas de negocio con referencia RN |
| DEC-040 | Tres niveles de organización: organización licenciataria → empresa (razón social) → sucursal | DP-07, opción (b) | CONFIRMADO (DEC-058) | Modelo de datos, permisos, licenciamiento |
| DEC-041 | Sin datos reales del primer escenario (DP-08), el diseño se parametriza: la unidad atendida es genérica (vehículo, maquinaria o equipo); vendedor y cajero pueden ser la misma persona o dos; bahías y técnicos son catálogos | DP-08 | PENDIENTE | Datos semilla, campos obligatorios de recepción, flujo de cobro |
| DEC-042 | Motor de base de datos: MySQL 8 | DP-04 | CONFIRMADO (DEC-058) | ADR-003, modelo físico |
| DEC-043 | Profundidad del CRM por entregas: notas, actividades, recordatorios, seguimiento de cotizaciones y presupuestos y vista única en E1 y E2; prospectos, oportunidades, embudo, segmentación e indicadores en V1 | DP-09 | CONFIRMADO (DEC-058) | Prioridades FR-CRM |
| DEC-044 | Venta en negativo: parámetro por sucursal, apagado por defecto, con permiso y registro; regularización al registrar la entrada | DP-10 | CONFIRMADO (DEC-058) | FR-INV-014, BR-INV-006 |
| DEC-045 | Costeo: promedio ponderado por empresa y sucursal | DP-11 | CONFIRMADO (DEC-058) | FR-INV-012, BR-INV-008 |
| DEC-046 | E1 incluye venta a crédito con límite y saldo, y abonos | DP-12 | CONFIRMADO (DEC-058) | FR-FIN-001 a FR-FIN-004 |
| DEC-047 | E1 incluye cotización con folio, vigencia y conversión a venta | DP-13 | CONFIRMADO (DEC-058) | FR-VEN-001 a FR-VEN-003 |
| DEC-048 | E1 incluye compra directa con recepción total o parcial y devolución a proveedor | DP-14 | CONFIRMADO (DEC-058) | FR-COM-001 a FR-COM-004 |
| DEC-049 | Catálogo inicial: el propio del cliente de validación, región MX; catálogo licenciado como integración futura | DP-16 | CONFIRMADO (DEC-058) | FR-AUT-003, FR-AUT-013 |
| DEC-050 | Taller: reserva al autorizar, salida al entregar la pieza al técnico, sin movimiento de inventario al cobrar | DP-18 | CONFIRMADO (DEC-058) | BR-TAL-006 a BR-TAL-010 |
| DEC-051 | Taller: el documento comercial nace en el cierre técnico; los anticipos son documentos previos que se aplican después | DP-19 | CONFIRMADO (DEC-058) | BR-TAL-012, FR-VEN-013 |
| DEC-052 | Clientes, proveedores, catálogo comercial y listas de precios a nivel empresa; existencias, cajas, folios y documentos a nivel sucursal; los usuarios pertenecen a la organización y se asignan a empresas y sucursales | DP-22 | CONFIRMADO (DEC-058) | Modelo lógico |
| DEC-053 | Bloque C adoptado en conjunto: nómina y contabilidad siguen en el mapa como módulos futuros (DP-17); roles configurables con semilla unificada (DP-21); formas de pago configurables y terminal bancaria sin integración en E1 (DP-24); vigencias de apartado y cotización como parámetros (DP-25); los cuatro agentes consumen especificaciones aprobadas (DP-32); limpieza del repositorio recomendada y no ejecutada (DP-33) | DP-17, 21, 24, 25, 32, 33 | CONFIRMADO (DEC-058) | Según el caso |
| DEC-054 | La unidad del cliente (bien atendible) es una entidad general de terceros; la extensión automotriz le agrega los datos de vehículo. Así el taller no depende obligatoriamente de la extensión automotriz | Análisis, Fase 2; resuelve el punto 4 de `propuesta-modularizacion.md` §2 | CONFIRMADO (DEC-058) | ADR-008 |
| DEC-055 | Almacenes pertenecen a inventarios y cajas a punto de venta; el núcleo solo conoce organización, empresa y sucursal | Análisis, Fase 3; ajusta `propuesta-modularizacion.md` §1 | CONFIRMADO (DEC-058) | Arquitectura modular |

Siguen PENDIENTES porque no admiten supuesto razonable y requieren dato del negocio: PAC (DP-15), política detallada de devoluciones (DP-20), RPO y RTO definitivos (DP-23; se usa la propuesta inicial como meta provisional), porcentajes de descuento y márgenes (DP-26), modelo de licenciamiento (DP-27), nombre del producto (DP-28), reglas de comisión (DP-29) y el módulo M-14 (DP-31).

## 6. Decisiones posteriores a la entrega del expediente

| ID | Decisión | Origen | Estado | Afecta |
|---|---|---|---|---|
| DEC-056 | Las Fases 2 a 5 quedan aprobadas como línea base del expediente | Dueño del producto, 2026-11-30 | CONFIRMADO | Todo el expediente |
| DEC-057 | La construcción usa cinco agentes: coordinador, dos programadores, revisor y aprobador. Los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo. Las reglas de agentes del repositorio de arranque se actualizan para reflejarlo y para alinearse con el expediente. Amplía DEC-021 | Dueño del producto, 2026-11-30 | CONFIRMADO | `10-sdd/metodologia-sdd.md` §4, `flujo-implementacion.md`, `plantillas.md` §3, Definition of Done; SC-001 |
| DEC-058 | Se confirman los supuestos de trabajo DEC-035 a DEC-055: pasan de PROPUESTO a CONFIRMADO. DEC-039 y DEC-041 siguen PENDIENTES porque dependen de documentos y datos que no se han aportado | Dueño del producto, 2026-11-30 | CONFIRMADO | Requisitos y reglas que citan esas decisiones; SRS §5; roadmap, Etapa 0 |
| DEC-059 | Se aceptan los trece ADR (ADR-001 a ADR-013). El dueño del producto los acepta también como responsable técnico. Desde hoy un ADR no se edita: se reemplaza con uno nuevo | Dueño del producto, 2026-11-30 | CONFIRMADO | `04-architecture/adr/`; documentos de arquitectura y especificaciones que los citan |
| DEC-060 | Se aprueban las especificaciones de la Etapa 1: SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001. Sus preguntas abiertas son valores de parámetros y no cambian el diseño; se definen antes de liberar | Dueño del producto, 2026-11-30 | CONFIRMADO | `08-specifications/`; roadmap, Etapa 0. Desde hoy esas tres especificaciones solo cambian por solicitud de cambio |
| DEC-061 | Se aprueba el plan técnico de la iteración IT-001 y sus decisiones técnicas: .NET 10; MySQL 8.4; Entity Framework Core con proveedor de MySQL, sujeto a verificar que exista uno compatible; migraciones como guiones SQL numerados por módulo con ejecutor propio; xUnit, pruebas de arquitectura y MySQL desechable para integración; GitHub Actions; detección automática de secretos; solución `Plataforma.sln` con código en español | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-001.md` en la raíz del repositorio; estrategia de migraciones y de pruebas |
| DEC-062 | El acceso a datos usa Pomelo 9 con Entity Framework Core 9 sobre .NET 10 (licencia MIT), y no el proveedor de Oracle, cuya licencia GPL-2.0 no es adecuada para un producto que se licencia e instala en servidores de clientes. Se sube a la versión 10 del ORM cuando Pomelo la publique. Ajusta la decisión D3 de DEC-061 | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-001.md`; capa de infraestructura; licenciamiento (DP-27) |
| DEC-063 | Tres decisiones técnicas surgidas de IT-001: (1) la consulta de salud responde 200 con estado `degradado` cuando la base no está disponible; (2) el error no controlado usa el tipo `error-interno` y el código `ERR-INTERNO`; (3) el servidor debe esperar a la base con reintentos acotados al arrancar, en lugar de abortar: se construye en una iteración siguiente | Responsable técnico, 2026-11-30 | CONFIRMADO | `04-architecture/catalogo-api.md` §1 y `/core/salud`; SC-002; cola de `docs/estado.md` |
| DEC-064 | Se acepta la iteración IT-001 (estructura de la solución y cimientos del servidor) y se integra a la rama principal. Quedan 21 pendientes registrados en su ficha; tres requieren decisión antes de la iteración de las primeras tablas: forma de las rutas, ADR-014 de acceso a datos y migraciones, y la opción de arrancar sin migrar | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-001.md` y `docs/estado.md` en la raíz del repositorio; pull request 1 |
| DEC-065 | Se aprueba el prototipo de interfaz del POS con su Design System (`Prototipo/` en la raíz del repositorio, commit `e60f605`, versión 12 del enlace) como referencia visual oficial: bajo esta línea se diseña todo el sistema. Comprende identidad visual y tokens (grafito con un acento azul, modo claro y oscuro, tarjetas elevadas en dos capas), componentes, patrones, distribución por tipo de pantalla, atajos (`F2`, `F3`, `F4`, `F8`, `F9`, `Ctrl K`) y la línea técnica de interfaz: Angular CDK con componentes propios, iconos Lucide y fuentes incluidas en la aplicación. No aprueba especificaciones ni plan técnico: entra a la construcción por la iteración de la aplicación web (IT-002) y por especificaciones aprobadas. Los datos, textos de ejemplo y flujos simulados del prototipo no fijan reglas de negocio; si chocan con una especificación o una regla BR, mandan estas | Dueño del producto, 2026-11-30 | CONFIRMADO | Todas las pantallas de la plataforma; IT-002; `04-architecture/diseno-interfaz.md` (SC-003); `Prototipo/GUIA-ANGULAR.md` |
| DEC-066 | Se acepta el ADR-014 «Acceso a datos y migraciones»: Entity Framework Core 10 con el proveedor `Microting.EntityFrameworkCore.MySql` 10.0.x (MIT) sobre .NET 10, porque Entity Framework Core 9 quedó sin soporte el 10 de noviembre de 2026 y Pomelo no ha publicado la versión 10; un contexto de datos por módulo y una transacción compartida por petición; identificador en `BINARY(16)` con orden RFC 9562; migraciones de todos los módulos del producto y sin lógica en la base; arrancar sin migrar significa «solo verificar» en producción; MySQL serie 8.4. Reemplaza la elección de Pomelo 9 de DEC-062; la exclusión del proveedor GPL de Oracle sigue vigente | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `04-architecture/adr/ADR-014-acceso-datos-migraciones.md`; `05-data-model/estrategia-migraciones.md` §3.1; `arquitectura-modular.md` §8; trabajo de la iteración 3 |
| DEC-067 | Las rutas de la API se escriben como rutas mínimas de ASP.NET Core, agrupadas por módulo, como quedaron en IT-001; no se usan controladores. Cada ruta se declara una sola vez, junto con su permiso; se elimina la doble declaración (módulo y mapeo). Las especificaciones cambian su fila «Controladores» por «Rutas»: las tres aprobadas por SC-004 y las dieciocho en Borrador en el mismo cambio | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `arquitectura-modular.md` §8; las 21 especificaciones (SC-004); `10-sdd/plantillas.md`; trabajo de la iteración 3 o de la del canal de peticiones |
| DEC-068 | Se aprueba el plan técnico de la iteración IT-003 (cambio del ORM a Entity Framework Core 10) y sus decisiones P1 a P5: numeración IT-003; `Microting.EntityFrameworkCore.MySql` 10.0.14 con el ORM en el último parche 10.0.x compatible y MySqlConnector 2.6.2; el formato del identificador lo impone el código y una cadena con otro formato detiene el arranque; la versión de MySQL es una constante en Compartido sin dependencia del ORM; la ejecuta programador-1 | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-003.md` y `docs/estado.md` en la raíz del repositorio |
| DEC-069 | Se acepta la iteración IT-003 (cambio del ORM a Entity Framework Core 10) y se integra a la rama principal (pull request 2, `14d63c2`). Quedan Entity Framework Core y Relational 10.0.15 —último parche permitido por P2— y `Microting.EntityFrameworkCore.MySql` 10.0.14. Los pendientes quedan en su ficha: la prueba de que cada contexto usa la cadena normalizada es criterio obligatorio de la iteración 3 | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-003.md` y `docs/estado.md` en la raíz del repositorio; pull request 2 |
| DEC-070 | Se aprueba el plan técnico de IT-004 (primeras tablas: organización, empresa y sucursal; SPEC-CORE-001, paso 2) y sus decisiones P1 a P9: usuarios y sesión van en IT-005; sin rutas HTTP de administración hasta que existan sesión y permisos; conexión y transacción por operación compartidas por los módulos, con la cadena normalizada en un solo lugar; rutas declaradas una vez con su permiso como metadato; estados de sucursal activa, suspendida y baja, sin operación de baja hasta que el negocio la defina; empresa con razón social e identificador fiscal obligatorios, normalizado y único por organización, sin validar su formato en el núcleo; columnas de origen y cambio desde la primera migración, con llave a usuarios en IT-005 y sin llave a dispositivos; puerto para que los módulos impidan una suspensión; la ejecuta programador-1 | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-004.md` y `docs/estado.md` en la raíz del repositorio |
| DEC-071 | Se aprueba el plan técnico de IT-002 (estructura de la aplicación web y base del Design System) y sus decisiones P1 a P8: Node 26.13.1 LTS, Angular y CDK 22.3, TypeScript 6.0, `@lucide/angular` en lugar de `lucide-angular`, Vitest, fuentes OFL incluidas; un solo espacio de trabajo con `ui` y `nucleo` como carpetas con alias y fronteras vigiladas por lint; CSS con variables; `tokens.css` pasa al código como fuente; `axe-core` (MPL-2.0) solo en pruebas; prueba de licencias npm; flujo de integración continua aparte; la ejecuta programador-2 en paralelo con IT-004. Además, **delegación vigente:** todo plan técnico de iteración que genere el coordinador queda aprobado y se ejecuta sin pedir aprobación. No delega la aceptación final de cada iteración, las decisiones de negocio ni los ADR nuevos | Dueño del producto y responsable técnico, 2026-11-30 | CONFIRMADO | `docs/iteraciones/IT-002.md`; todas las fichas de iteración siguientes; DEC-032 se cumple con esta aprobación anticipada |

Alcance de DEC-056: aprueba los documentos como línea base; desde hoy todo cambio sigue `10-sdd/control-cambios.md`. La aprobación se dio sobre el conjunto; los supuestos DEC-035 a DEC-055 se confirmaron después, el mismo día, con DEC-058. Tampoco cierra los datos PENDIENTES del párrafo anterior ni aprueba cada especificación para construirse: una especificación pasa a Aprobada cuando no tiene preguntas abiertas que la bloqueen (`10-sdd/metodologia-sdd.md` §3).

Alcance de DEC-058: confirma las decisiones, no los datos. Siguen PENDIENTES los puntos del párrafo final de la sección 5 (PAC, devoluciones, RPO y RTO, descuentos y márgenes, licenciamiento, nombre, comisiones, M-14), los datos reales del cliente de validación y los documentos de origen (DEC-039, DEC-041). Los requisitos que el análisis propuso sin apoyo en una decisión del registro conservan su estado PROPUESTO. Los ADR se aceptaron después, con DEC-059.
