# Matriz de riesgos

Fase 1 — 2026-11-29

Probabilidad e impacto: Alta, Media, Baja. Exposición = combinación de ambas.

## 1. Riesgos de negocio y de proyecto

| ID | Riesgo | Prob. | Impacto | Exposición | Mitigación propuesta | Relacionado |
|---|---|---|---|---|---|---|
| R-01 | El compromiso con el cliente (Fase 1 en un sprint de 14 días, pago contra aceptación) es incompatible con cinco fases de ingeniería previas al código. Se incumple el contrato o se abandona el método | Alta | Alta | **Crítica** | Decidir de inmediato (DP-01). Opción recomendada: acotar las Fases 2 a 5 al alcance de la primera entrega y avanzar por módulos, de modo que la especificación de la fundación y del catálogo esté lista en días, no la de todo el producto | C-32 |
| R-02 | Ampliar el alcance a plataforma multi-giro retrasa la entrega al único cliente que paga y la plataforma se queda sin validación real | Alta | Alta | **Crítica** | Regla 20 de D-15: no sacrificar la refaccionaria por la abstracción. Solo se generaliza lo que no cuesta entrega: estructura de módulos y nombres; las reglas del giro se quedan en su extensión | DP-02 |
| R-03 | Los documentos de origen (FRD, backlog, propuesta, modelo de datos) no están en el repositorio; el análisis se apoya en resúmenes y puede contradecir lo pactado | Alta | Alta | **Crítica** | Obtenerlos antes de la Fase 2 (DP-06) | X-01 a X-07 |
| R-04 | El taller se le prometió al cliente como "central" pero no aparece en las fases comerciales conocidas; expectativa sin fecha | Media | Alta | Alta | Revisar la propuesta comercial y acordar la entrega del taller | C-06, DP-02 |
| R-05 | La carga del catálogo y de los datos reales (precios, existencias) es lo que más retrasa la apertura y depende del cliente | Alta | Alta | Alta | Arrancar la captura en paralelo con plantillas; validar los datos de la marca menor contra el catálogo impreso | D-02 §14.8 |
| R-06 | Decisiones tomadas sin registro (anotaciones dentro de D-01 §16 sin fecha ni autor) se pierden o se reinterpretan | Media | Media | Media | Registro de decisiones único (`registro-decisiones.md`) con fecha y responsable | DEC-010 a DEC-014 |
| R-07 | Un solo dueño de producto y un equipo basado en agentes: las aprobaciones son el cuello de botella | Alta | Media | Alta | Agrupar decisiones por paquetes; cada documento trae recomendación para decidir rápido | — |
| R-08 | Dependencia de terceros sin contratar: PAC, catálogo licenciado, decodificador de VIN, WhatsApp, terminales de pago | Media | Alta | Alta | Diseñar cada integración como puerto configurable; elegir el PAC antes de especificar el módulo fiscal | DP-15, DP-16 |

## 2. Riesgos de arquitectura

| ID | Riesgo | Prob. | Impacto | Exposición | Mitigación propuesta | Relacionado |
|---|---|---|---|---|---|---|
| R-10 | Dos bases de código (Laravel y ASP.NET Core) con las mismas reglas de negocio divergen; el modo emergencia en Laravel exigiría reimplementar la venta completa en PHP | Alta | Alta | **Crítica** | Un solo backend desplegable en modo sucursal y en modo central | C-01, DP-03 |
| R-11 | El modo emergencia escribe en la base central mientras el servidor local tiene operaciones sin sincronizar: folios duplicados, existencia irreal, doble timbrado | Alta | Alta | **Crítica** | No ofrecerlo hasta que la sincronización esté probada; mientras tanto, procedimiento de restauración rápida del servidor local y respaldo frecuente | C-05, DP-05 |
| R-12 | El servidor local de la sucursal es un punto único de falla; las fuentes lo reconocen y lo dejan pendiente | Media | Alta | Alta | Definir RPO y RTO; respaldo automático probado; equipo de reemplazo o imagen de restauración | DP-23 |
| R-13 | Abstracción prematura del núcleo: tablas y servicios genéricos (atributos dinámicos, documentos universales) que complican las consultas y el rendimiento del mostrador | Media | Alta | Alta | El núcleo ofrece servicios, no un metamodelo. Los módulos tienen tablas propias y explícitas | D-15 §7 |
| R-14 | Dependencias circulares entre ventas, taller, inventario y CRM | Media | Alta | Alta | Dirección única de dependencias y eventos de dominio para las integraciones opcionales | `propuesta-modularizacion.md` |
| R-15 | `SucursalId` obligatorio en todos los maestros impide compartir clientes, crédito y catálogo entre sucursales | Media | Alta | Alta | Definir el nivel de cada entidad antes del modelo lógico | C-28, DP-22 |
| R-16 | Modelo de empresa que no distingue inquilino de razón social obliga a rehacer el aislamiento de datos al vender a un segundo cliente | Media | Alta | Alta | Decidirlo antes del modelo de datos | DP-07 |
| R-17 | Elegir MySQL o MariaDB tarde: las migraciones y consultas escritas para uno fallan en el otro | Media | Media | Media | Decidir antes de la Fase 3 | C-02, DP-04 |
| R-18 | La sincronización se pospone y el modelo nace sin identificadores globales ni outbox; agregarlos después obliga a migrar todas las tablas | Media | Alta | Alta | Identificador global, marcas de origen y tabla outbox desde la primera migración, aunque el envío esté apagado | DEC-004 |
| R-19 | Archivos binarios (fotos del taller, imágenes del catálogo, XML) llenan el disco local y no entran en el diseño de sincronización | Media | Media | Media | Servicio de archivos con cuotas, compresión y política de sincronización propia | G-CORE-06 |
| R-20 | Actualizar la aplicación en varios servidores locales con esquemas en versiones distintas rompe la sincronización | Media | Alta | Alta | Versión de esquema en cada evento; migraciones compatibles hacia atrás; procedimiento de actualización | G-CORE-14 |

## 3. Riesgos funcionales

| ID | Riesgo | Prob. | Impacto | Exposición | Mitigación propuesta | Relacionado |
|---|---|---|---|---|---|---|
| R-30 | Doble descuento de inventario entre taller y POS | Alta si no se decide | Alta | **Crítica** | Esquema de `analisis-taller.md` §4 | C-22, DP-18 |
| R-31 | Doble cobro o doble facturación de una orden de servicio | Media | Alta | Alta | Un solo documento comercial por orden y por concepto; RN-18 aplicada también a órdenes | C-23, DP-19 |
| R-32 | Pérdida de funcionalidades de D-01 que D-02 dejó sin módulo: compras completas, cuentas por pagar, tesorería, pedidos | Alta | Media | Alta | Línea base CAP y verificación de cobertura en la Fase 2 | C-15 |
| R-33 | El modelo vehicular marca-modelo-año-motor no encaja con tractocamiones, remolques y maquinaria del cliente real | Media | Alta | Alta | Validar con datos reales del catálogo de muelles antes de fijar el modelo | DP-08 |
| R-34 | Venta en negativo sin regla de regularización descuadra existencias y costo promedio | Media | Alta | Alta | Regla completa antes de habilitar el parámetro | C-03, DP-10 |
| R-35 | Crédito compartido por empresa con sucursales desconectadas permite exceder el límite | Media | Media | Media | Política de crédito offline (tope local, vigencia del saldo conocido) | D-01 §10.4 |
| R-36 | Flujo fiscal no validado con PAC ni contador: rechazo de timbrado en producción | Media | Alta | Alta | Validación previa obligatoria, ya exigida por D-01 §7.12 y D-07 | DP-15 |
| R-37 | CRM sin definición se construye como "pantalla de notas" y no cumple la promesa de plataforma ERP + CRM | Media | Media | Media | Fijar profundidad (DP-09) y definir requisitos propios en la Fase 2 | G-CRM |
| R-38 | Datos personales y fiscales reales en pruebas, repositorio o bitácoras | Media | Alta | Alta | Datos de prueba anonimizados; revisión en cada entrega; política de retención | G-CORE-12 |
| R-39 | El taller se usa en tabletas con mala señal de red dentro de la nave | Media | Media | Media | Probar la cobertura de la LAN; captura de fotos tolerante a cortes | CAP-136 |

## 4. Riesgos más altos y acción inmediata

| Orden | Riesgo | Acción que lo destraba |
|---|---|---|
| 1 | R-01, R-02 | Resolver DP-01 y DP-02 |
| 2 | R-03 | Aportar los documentos faltantes (DP-06) |
| 3 | R-10, R-11 | Resolver DP-03 y DP-05 |
| 4 | R-30 | Aceptar o corregir el esquema de consumo del taller (DP-18) |
| 5 | R-16, R-15 | Resolver DP-07 y DP-22 antes del modelo de datos |
