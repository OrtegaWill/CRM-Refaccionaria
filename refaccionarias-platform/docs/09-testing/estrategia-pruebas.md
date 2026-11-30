# Estrategia de pruebas

Fase 5 — 2026-11-29 — Estado: PROPUESTO

## 1. Principio

En desarrollo guiado por especificaciones, la prueba es la forma ejecutable de la especificación. Un criterio de aceptación que no puede convertirse en prueba automática está mal escrito y se corrige antes de programar.

## 2. Qué se protege primero

Por el daño que causaría una falla, en este orden:

1. **Inventario**: que ningún movimiento se pierda, se edite o se duplique (BR-INV-001, 002, 009).
2. **Dinero**: que pagos, saldos y cortes cuadren (BR-VEN-008, BR-POS-003, BR-FIN-004).
3. **Aislamiento**: que nadie vea ni toque datos de otra empresa o sucursal (BR-CORE-001).
4. **Autorización del cliente en el taller**: que nada se haga ni se surta sin ella (BR-TAL-003, 004).
5. **Lo fiscal**: una venta, una factura (BR-FIS-002).
6. **Fronteras de la plataforma**: que el núcleo no conozca el giro y que los módulos no se crucen (NFR-MAN-01, 02).

## 3. Niveles

| Nivel | Qué verifica | Con qué | Cuándo corre | Meta |
|---|---|---|---|---|
| Unitarias | Reglas de dominio puras: cálculo de precio, costo promedio, máquina de estados, condiciones de cierre | Sin base ni red | En cada cambio | 100 % de las reglas BR de la entrega con caso positivo y negativo (NFR-MAN-03) |
| De arquitectura | Dependencias permitidas entre módulos; palabras prohibidas en el núcleo; toda ruta declara permiso | Análisis del código compilado | En cada cambio | Cero violaciones |
| De integración | Un caso de uso completo contra MySQL real: transacción, bloqueos, llaves únicas, eventos, bitácora | Base de datos desechable por ejecución | En cada integración | Todos los casos de uso de la entrega |
| De contrato | Que la API responde como dice la especificación: rutas, cuerpos, códigos, errores | Descripción generada contra la especificación | En cada integración | 100 % de las operaciones |
| De aceptación | Los escenarios Gherkin de `criterios-aceptacion.md` y de las historias | Mismos escenarios, ejecutados contra la API y, los que lo requieren, contra la interfaz | En cada integración | 100 % de los escenarios de la entrega |
| De extremo a extremo | Los dos flujos de D-15 §8 por la interfaz | Navegador automatizado | Diario y antes de liberar | Los flujos de `pruebas-integracion.md` |
| De concurrencia | Última pieza, folios, turno único, entregas simultáneas | Peticiones paralelas contra la base real | Diario | Sin duplicados ni saldos incorrectos |
| De propiedad | Invariantes ante secuencias aleatorias: saldo = suma de movimientos; reservado = reservas activas; saldo por cobrar = importe − aplicaciones | Generación aleatoria de operaciones | Diario | Sin contraejemplos |
| De seguridad | `pruebas-seguridad.md` | Automáticas y revisión | En cada integración y antes de liberar | Sin hallazgos altos o críticos |
| De rendimiento | Los indicadores NFR-REN con el volumen de referencia | Datos sintéticos | Antes de liberar | Dentro de la meta |
| De migración | Base vacía hasta la última versión; versión anterior hasta la última | Integración continua | En cada cambio de esquema | Sin intervención manual |
| De recuperación | Respaldo, restauración en equipo limpio, verificación de saldos y folios | Procedimiento con guion | Antes de liberar | Dentro de las metas de DP-23 |
| De instalación | Instalación completa en equipo limpio siguiendo la guía | Manual con lista | Antes de liberar | 4 horas o menos (NFR-INS-01) |
| De aceptación del cliente | Operación real con sus datos | El cliente de validación | Al final de la entrega | Criterio de salida de la entrega |

## 4. Reglas

1. Las pruebas de integración usan MySQL 8 real, nunca un sustituto en memoria: los bloqueos, las llaves únicas y los tipos son parte de lo que se prueba.
2. Cada prueba crea sus datos y no depende del orden.
3. El tiempo se controla con un reloj inyectable; ninguna prueba espera tiempo real para probar un vencimiento.
4. Los sistemas externos se sustituyen por adaptadores simulados; el PAC se prueba además en su ambiente de pruebas antes de liberar.
5. Ningún dato real de clientes, fiscal o personal en las pruebas ni en el repositorio (NFR-SEG-07). El catálogo del cliente de validación puede usarse sin precios ni datos de terceros.
6. Una prueba que falla de forma intermitente es un defecto: se arregla o se elimina, no se reintenta.
7. Cada defecto encontrado en validación se reproduce primero con una prueba y después se corrige.
8. Toda prueba lleva en su nombre o etiqueta el identificador del criterio, la regla o el caso que verifica.

## 5. Plantillas reutilizables

Para que el costo de probar lo transversal no dependa de la disciplina de cada historia:

| Plantilla | Se aplica a | Verifica |
|---|---|---|
| Aislamiento | Cada recurso de la API | Un usuario de otra sucursal y de otra empresa recibe "no encontrado" al leer, modificar y listar |
| Permiso | Cada operación | Sin el permiso: rechazo. Con módulo deshabilitado: rechazo. Con terminal de tipo no admitido: rechazo |
| Idempotencia | Cada operación de escritura | Repetir con la misma clave: misma respuesta y un solo efecto. Misma clave y otro cuerpo: rechazo |
| Bitácora | Cada acción sensible | Existe el registro con usuario, terminal, valores y autorización |
| Evento | Cada operación sincronizable | Hay evento si y solo si la operación se confirmó |
| Concurrencia de versión | Cada recurso editable | La segunda modificación con versión vieja recibe conflicto |

## 6. Datos de prueba

| Conjunto | Contenido | Uso |
|---|---|---|
| Mínimo | Una organización, una empresa, dos sucursales, usuarios por rol, diez productos, dos servicios, tres clientes, un proveedor | Unitarias e integración |
| De demostración | Refaccionaria y taller ficticios completos | Extremo a extremo, capacitación, demostraciones |
| De volumen | 50 000 productos, 2 millones de movimientos, 500 000 documentos | Rendimiento |
| Catálogo real sin precios | Los 389 productos, 386 aplicaciones y 450 referencias cruzadas del cliente de validación | Búsqueda y compatibilidad |

La segunda sucursal y la segunda empresa del conjunto mínimo existen para las pruebas de aislamiento, aunque E1 se instale con una sola.

## 7. Responsables

| Actividad | Quién |
|---|---|
| Escribir pruebas junto con el código | Programador |
| Verificar que cada criterio y cada regla tenga prueba | Revisor |
| Mantener plantillas, datos y pruebas de extremo a extremo | Responsable de calidad |
| Pruebas de recuperación e instalación | Implementador |
| Validación fiscal | Contador |
| Aceptación | Cliente de validación |

## 8. Documentos relacionados

`plan-pruebas.md` (qué se prueba en cada entrega), `casos-prueba.md` (catálogo de casos), `pruebas-integracion.md` (escenarios entre módulos), `pruebas-seguridad.md`, `matriz-trazabilidad.md`.
