# Requisitos no funcionales

Fase 2 — 2026-11-29 — Estado del documento: borrador para aprobación

Las fuentes dan principios sin métricas [D-01 §11]. Aquí cada requisito lleva un indicador medible. **Todas las cifras son metas PROPUESTAS**: sirven para diseñar y probar, y deben confirmarse con el dueño del producto y con mediciones en el equipo real de la sucursal. Donde la cifra depende de una decisión pendiente se indica.

Entorno de referencia para medir: servidor de sucursal de gama de oficina (4 núcleos, 16 GB, disco de estado sólido), red local cableada, 10 terminales simultáneas, catálogo de 50 000 productos y 2 millones de movimientos de inventario. El cliente de validación arranca muy por debajo (389 productos); la referencia busca que el diseño no se agote en la primera versión comercial.

## 1. Seguridad

| ID | Requisito | Indicador | Entrega | Fuente | Estado |
|---|---|---|---|---|---|
| NFR-SEG-01 | Contraseñas con derivación resistente y sal por usuario | Ninguna contraseña recuperable en la base; revisión de código y prueba | E1 | D-05 §8 | CONFIRMADO |
| NFR-SEG-02 | Comunicación cifrada entre terminal y servidor, y entre sucursal y central | 100 % de las peticiones por TLS 1.2 o superior, también en red local | E1 | D-05 §8 (remotas); local PROPUESTO | PROPUESTO |
| NFR-SEG-03 | Bloqueo por intentos fallidos | 5 fallos consecutivos bloquean la cuenta 15 minutos; 3 bloqueos en un día la dejan bloqueada hasta que el administrador la libere; el bloqueo es por cuenta, no por terminal | E1 | D-01 §11.3; DEC-085 | CONFIRMADO (DEC-085) |
| NFR-SEG-04 | Sesión con vencimiento y bloqueo por inactividad | ~~Bloqueo de pantalla a los 10 minutos sin uso; parámetro por tipo de terminal~~ Sin bloqueo por inactividad; vencimiento de la sesión según DEC-085 | E1 | CAP-012 | **DESCARTADO** (DEC-092, SC-009) |
| NFR-SEG-05 | Secretos fuera del código y del repositorio | Cero secretos detectados por el análisis automático en cada integración | E1 | D-04, D-05 §8 | CONFIRMADO |
| NFR-SEG-06 | Autorización verificada en el servidor en cada petición | 100 % de los puntos de acceso con prueba de acceso denegado | E1 | D-05 §1 | CONFIRMADO |
| NFR-SEG-07 | Sin datos fiscales ni personales reales en ambientes de prueba ni en el repositorio | Revisión en cada liberación | E1 | D-04 | CONFIRMADO |
| NFR-SEG-08 | Protección contra las fallas comunes de aplicaciones web (inyección, control de acceso roto, exposición de datos) | Sin hallazgos altos o críticos en la revisión de seguridad de cada entrega | E1 | D-15 §2.2 | PROPUESTO |

## 2. Rendimiento

| ID | Requisito | Indicador (percentil 95, entorno de referencia) | Entrega | Estado |
|---|---|---|---|---|
| NFR-REN-01 | Búsqueda de productos | Resultados en 1 segundo o menos | E1 | PROPUESTO |
| NFR-REN-02 | Agregar una línea a la venta | 300 milisegundos o menos | E1 | PROPUESTO |
| NFR-REN-03 | Confirmar una venta de 10 líneas con pago | 2 segundos o menos | E1 | PROPUESTO |
| NFR-REN-04 | Consulta de existencia de un producto | 500 milisegundos o menos | E1 | PROPUESTO |
| NFR-REN-05 | Apertura del tablero del taller con 100 órdenes abiertas | 2 segundos o menos | E2 | PROPUESTO |
| NFR-REN-06 | Reporte operativo de un mes | 10 segundos o menos; los más pesados se generan en segundo plano | E1 | PROPUESTO |
| NFR-REN-07 | Carga inicial de la aplicación en la terminal con caché | 3 segundos o menos | E1 | PROPUESTO |

Fuente común: D-01 §11.1 ("respuesta rápida en mostrador"), sin cifras.

## 3. Disponibilidad, respaldo y recuperación

| ID | Requisito | Indicador | Entrega | Fuente | Estado |
|---|---|---|---|---|---|
| NFR-DIS-01 | La sucursal opera sin internet | 100 % de las funciones de mostrador, caja, inventario y taller disponibles sin internet; solo se difiere lo que exige un tercero (timbrado, pagos en línea). **Salvo la sucursal en modo `publico`:** excepción aprobada por Ortega el 2026-12-29 (DEC-342); sin internet, esa sucursal no vende | E1 | DEC-001, DEC-038, DEC-342 | CONFIRMADO |
| NFR-DIS-02 | Disponibilidad del servidor de sucursal en horario de operación | 99,5 % mensual, sin contar cortes de energía sin respaldo | E1 | D-01 §11.2 | PROPUESTO (cifra) |
| NFR-RES-01 | Respaldo automático | Respaldo completo **diario**, fuera del horario de operación (SC-012) | E1 | CAP-147 | CONFIRMADO (DEC-121) |
| NFR-RES-02 | Copia fuera del servidor | Copia cifrada en otro equipo o en la nube al menos una vez al día | E1 | CAP-147 | CONFIRMADO |
| NFR-RES-03 | Pérdida máxima de datos ante falla del servidor (RPO) | **1 día** hoy; **15 minutos** (configurable de 5 a 60) al entrar el respaldo incremental (DEC-306) | E1 | DP-23 | CONFIRMADO (DEC-121) |
| NFR-RES-04 | Tiempo máximo de recuperación (RTO) | 4 horas con equipo de reemplazo disponible | E1 | DP-23 | PENDIENTE; meta provisional |
| NFR-RES-05 | Restauración probada | Una restauración completa exitosa antes de cada liberación y al menos cada trimestre en producción | E1 | CAP-147 | CONFIRMADO |
| NFR-RES-06 | Retención de respaldos | **2 semanas** (14 diarios) en el segundo disco, con el binlog de 14 días; copia externa (USB rotado): 30 diarios y mensuales hasta **2 años** (DEC-306) | E1 | DP-23 | CONFIRMADO (DEC-120, DEC-121) |

## 4. Integridad y auditabilidad

| ID | Requisito | Indicador | Entrega | Fuente | Estado |
|---|---|---|---|---|---|
| NFR-INT-01 | Operaciones atómicas | Ninguna venta, recepción, traspaso o entrega de refacción queda a medias ante una falla; prueba de interrupción | E1 | D-01 §11.4 | CONFIRMADO |
| NFR-INT-02 | Idempotencia | Repetir una petición con la misma clave produce el mismo resultado y un solo efecto; prueba con 100 repeticiones concurrentes | E1 | D-01 §10 | CONFIRMADO |
| NFR-INT-03 | Saldos consistentes | Diferencia cero entre saldo y suma de movimientos en la verificación diaria | E1 | RN-14 | CONFIRMADO |
| NFR-INT-04 | Integridad referencial en la base de datos | 100 % de las relaciones con llave foránea declarada, salvo las referencias genéricas a documento de origen, que se validan en la aplicación | E1 | D-15 §4 | CONFIRMADO |
| NFR-INT-05 | Concurrencia en existencias | Dos ventas simultáneas de la última pieza: una sola se confirma | E1 | Análisis | PROPUESTO |
| NFR-AUD-01 | Cobertura de bitácora | 100 % de las acciones sensibles de `permisos.md` con registro | E1 | RN-28 | CONFIRMADO |
| NFR-AUD-02 | Conservación de la bitácora | 5 años en línea o archivada | E1 | Análisis | PROPUESTO; el plazo debe validarse con el contador |
| NFR-AUD-03 | Trazabilidad de la operación | Desde cualquier movimiento de inventario o pago se llega a su documento de origen, y de este a su usuario y terminal | E1 | BR-INV-003 | CONFIRMADO |

## 5. Operación sin conexión y sincronización

| ID | Requisito | Indicador | Entrega | Fuente | Estado |
|---|---|---|---|---|---|
| NFR-OFF-01 | Nivel 1: sin internet, con red local y servidor de sucursal | Operación completa por tiempo indefinido. **Salvo la sucursal en modo `publico`:** excepción aprobada por Ortega el 2026-12-29 (DEC-342); sin internet, esa sucursal no vende | E1 | DEC-038, DEC-342 | CONFIRMADO |
| NFR-OFF-02 | Aviso de estado | La terminal muestra el cambio de estado de conexión en 10 segundos o menos | E1 | CAP-140 | PROPUESTO (cifra) |
| NFR-OFF-03 | Tolerancia de la terminal a microcortes de red local | Una petición en curso se reintenta con la misma clave sin duplicar | E1 | NFR-INT-02 | PROPUESTO |
| NFR-OFF-04 | Nivel 2: terminal sin servidor de sucursal | Venta de contado con folio provisional | V2 | DEC-038, RN-23 | CONFIRMADO |
| NFR-SIN-01 | Atraso de sincronización con conexión estable | Eventos entregados al nivel central en 5 minutos o menos | V1 | D-01 §10 | PROPUESTO (cifra) |
| NFR-SIN-02 | Sin pérdida ni duplicado | Cero operaciones perdidas o duplicadas tras una prueba de 72 horas sin conexión y reconexión | V1 | DEC-004 | CONFIRMADO |
| NFR-SIN-03 | Frescura visible | Todo dato consolidado muestra la fecha y hora de la última sincronización de su sucursal | V1 | CAP-144 | CONFIRMADO |

## 6. Escalabilidad y capacidad

| ID | Requisito | Indicador | Entrega | Estado |
|---|---|---|---|---|
| NFR-ESC-01 | Terminales por sucursal | 20 simultáneas sin degradar los indicadores de rendimiento | E1 | PROPUESTO |
| NFR-ESC-02 | Volumen por sucursal | 100 000 productos, 5 millones de movimientos, 1 millón de documentos | V1 | PROPUESTO |
| NFR-ESC-03 | Sucursales por organización | 50 sin cambios de arquitectura | V1 | PROPUESTO |
| NFR-ESC-04 | Organizaciones en los servicios centrales | Varias, con aislamiento de datos verificado | V1 | CONFIRMADO (DEC-040) |

## 7. Mantenibilidad

| ID | Requisito | Indicador | Entrega | Estado |
|---|---|---|---|---|
| NFR-MAN-01 | Fronteras de módulo verificadas automáticamente | Cero referencias prohibidas entre módulos en la prueba de arquitectura de cada integración | E1 | PROPUESTO |
| NFR-MAN-02 | El núcleo no conoce el giro | Cero menciones a producto, vehículo, parte u orden de servicio en el código y en las tablas de CORE; prueba automática | E1 | CONFIRMADO [D-15 §2] |
| NFR-MAN-03 | Cobertura de pruebas de las reglas de negocio | 100 % de las reglas BR de la entrega con al menos una prueba automática | E1 | PROPUESTO |
| NFR-MAN-04 | Migraciones de base de datos versionadas y repetibles | Una base vacía llega al esquema vigente solo con migraciones | E1 | CONFIRMADO [D-15 §4] |
| NFR-MAN-05 | Documentación al día | Ninguna funcionalidad se da por terminada sin actualizar su especificación | E1 | CONFIRMADO [D-15 §5.3] |

## 8. Usabilidad y accesibilidad

| ID | Requisito | Indicador | Entrega | Estado |
|---|---|---|---|---|
| NFR-USA-01 | Venta de mostrador operable con teclado | Una venta de contado de tres líneas se completa sin ratón | E1 | CONFIRMADO [CAP-102] |
| NFR-USA-02 | Aprendizaje | Un cajero nuevo completa venta, cobro y corte tras 2 horas de capacitación | E1 | PROPUESTO |
| NFR-USA-03 | Interfaz adaptable | Mostrador y administración en escritorio (1366 × 768 o más); taller y bodega en tableta (768 de ancho) y teléfono | E1 escritorio; E2 tableta y teléfono | CONFIRMADO [D-15 §4] |
| NFR-USA-04 | Mensajes de error | Todo error indica qué pasó y qué puede hacer el usuario; ningún mensaje técnico sin traducir | E1 | PROPUESTO |
| NFR-USA-05 | Accesibilidad | Contraste y tamaño de texto conforme a WCAG 2.1 nivel AA en las pantallas de operación | V1 | PROPUESTO |
| NFR-USA-06 | Idioma y formatos | Español de México; fechas, moneda y separadores según la empresa; textos preparados para traducción | E1 | PROPUESTO |

## 9. Observabilidad

| ID | Requisito | Indicador | Entrega | Estado |
|---|---|---|---|---|
| NFR-OBS-01 | Registro técnico estructurado con identificador de correlación por petición | 100 % de las peticiones | E1 | PROPUESTO |
| NFR-OBS-02 | Verificación de salud | Punto de consulta de salud del servidor y de la base | E1 | PROPUESTO |
| NFR-OBS-03 | Alertas operativas | Aviso al administrador ante: respaldo fallido, disco sobre 85 %, saldos inconsistentes, cola de timbrado detenida, tarea programada fallida | E1 | PROPUESTO |
| NFR-OBS-04 | Los registros técnicos no contienen contraseñas, llaves ni datos fiscales completos | Revisión en cada entrega | E1 | PROPUESTO |

## 10. Compatibilidad, instalación y actualización

| ID | Requisito | Indicador | Entrega | Fuente | Estado |
|---|---|---|---|---|---|
| NFR-COM-01 | Navegadores | Versiones vigentes de Chrome y Edge; Safari en tableta | E1 | Análisis | PROPUESTO |
| NFR-COM-02 | Servidor de sucursal | Windows y Linux de 64 bits: el producto debe funcionar en ambos y el sistema operativo no debe ser impedimento | E1 | D-01 §4.1; DEC-085 | CONFIRMADO (DEC-085) |
| NFR-COM-03 | Impresión | Impresoras térmicas de 58 y 80 milímetros y hoja carta | E1 | CAP-106 | PROPUESTO |
| NFR-INS-01 | Instalación de una sucursal | Procedimiento documentado y repetible; 4 horas o menos sin contar la carga de datos | E1 | D-02 §7.1 | PROPUESTO (cifra) |
| NFR-ACT-01 | Actualización | Con respaldo previo automático, migraciones automáticas y vuelta atrás documentada; ventana de 30 minutos o menos | E1 | D-15 §2.2 | PROPUESTO |
| NFR-ACT-02 | Compatibilidad entre versiones | El nivel central acepta eventos de sucursales con una versión menor anterior | V1 | D-05 §1 ("versión del esquema") | PROPUESTO |

## 11. Protección de datos

| ID | Requisito | Indicador | Entrega | Estado |
|---|---|---|---|---|
| NFR-PRO-01 | Datos personales mínimos y con finalidad | Inventario de datos personales por módulo en el diccionario de datos | E1 | PROPUESTO |
| NFR-PRO-02 | Aviso de privacidad y consentimiento para comunicaciones | Registro de consentimiento por contacto antes de enviar mensajes comerciales | V1 | PROPUESTO; debe validarse con asesoría legal (legislación mexicana de protección de datos personales) |
| NFR-PRO-03 | Respaldos y archivos cifrados | 100 % de las copias externas cifradas | E1 | CONFIRMADO [CAP-147] |
| NFR-PRO-04 | Fotografías y firmas con acceso controlado | Solo usuarios con permiso sobre la orden o el tercero | E2 | PROPUESTO |

## 12. Resumen

67 requisitos no funcionales en 11 áreas. Las cifras de respaldo y recuperación dependen de DP-23; el sistema operativo del servidor y el modelo de terminales, de DP-08.
