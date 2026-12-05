# Lista de verificación de liberación

Fase 5 — 2026-11-29 — Estado: PROPUESTO

Se ejecuta completa antes de liberar una entrega (E1, E2, V1) al cliente, y en su parte aplicable antes de cada versión de corrección. Cada punto se marca con evidencia, no con una palabra. Un punto sin cumplir detiene la liberación, salvo decisión escrita del dueño del producto que acepte el riesgo.

Responsables: **A** aprobador, **R** revisor, **T** responsable técnico, **I** implementador, **D** dueño del producto, **C** contador, **CL** cliente.

## 1. Alcance y aprobaciones

| # | Punto | Resp. |
|---|---|---|
| 1.1 | Todas las historias "debe" de la entrega están terminadas según la Definition of Done | A |
| 1.2 | Las historias "debería" pendientes tienen decisión escrita y entrega destino | D |
| 1.3 | Todas las especificaciones de la entrega están en estado Implementada y describen lo construido | A |
| 1.4 | No hay solicitudes de cambio abiertas que afecten la entrega | A |
| 1.5 | Ningún requisito de la entrega sigue en estado PENDIENTE o CONTRADICTORIO | D |
| 1.6 | Los supuestos de trabajo de los que depende la entrega están confirmados o aceptados expresamente | D |

## 2. Pruebas

| # | Punto | Resp. |
|---|---|---|
| 2.1 | 100 % de los criterios de aceptación de la entrega pasan como pruebas automáticas | R |
| 2.2 | 100 % de las reglas de negocio de la entrega tienen prueba en verde | R |
| 2.3 | Los flujos de extremo a extremo de la entrega pasan por la interfaz (`PI-COM-01`; en E2, `PI-TAL-01`) | R |
| 2.4 | Las pruebas de concurrencia y de propiedad pasan en las últimas siete ejecuciones diarias | R |
| 2.5 | Las pruebas de plataforma `PI-PLA-01` a `PI-PLA-05` pasan | R |
| 2.6 | Los indicadores de rendimiento se cumplen con el volumen de referencia | T |
| 2.7 | La matriz de trazabilidad no tiene requisitos de la entrega sin prueba | A |
| 2.8 | Cero defectos críticos y altos abiertos; los medios tienen plan | A |

## 3. Seguridad

| # | Punto | Resp. |
|---|---|---|
| 3.1 | `pruebas-seguridad.md` completa, sin hallazgos altos o críticos | R |
| 3.2 | Revisión manual de seguridad por alguien que no escribió el código | T |
| 3.3 | Sin secretos, datos fiscales reales ni datos personales reales en el repositorio y los artefactos | R |
| 3.4 | Análisis de dependencias sin fallas conocidas altas o críticas | T |
| 3.5 | La instalación no deja cuentas ni contraseñas por defecto | I |
| 3.6 | La cuenta de base de datos de la aplicación tiene privilegios mínimos | I |

## 4. Datos y migraciones

| # | Punto | Resp. |
|---|---|---|
| 4.1 | Una base vacía llega al esquema de la versión solo con migraciones | T |
| 4.2 | La versión anterior, con datos, migra y pasa la verificación posterior | T |
| 4.3 | Las migraciones largas están identificadas y su duración medida | T |
| 4.4 | El diccionario de datos y el catálogo de tablas coinciden con el esquema | A |
| 4.5 | La verificación de saldos, folios y referencias huérfanas pasa después de migrar | T |

## 5. Operación

| # | Punto | Resp. |
|---|---|---|
| 5.1 | Instalación completa en equipo limpio siguiendo la guía, dentro del tiempo meta | I |
| 5.2 | Respaldo automático configurado; copia externa cifrada funcionando | I |
| 5.3 | Restauración completa probada en equipo distinto, con verificación de saldos y folios | I |
| 5.4 | Actualización desde la versión anterior probada, con respaldo previo y vuelta atrás | I |
| 5.5 | Alertas probadas: respaldo fallido, disco, saldos inconsistentes, cola de timbrado, tarea fallida | I |
| 5.6 | Punto de salud y registros técnicos disponibles | T |
| 5.7 | Certificado local vigente y fecha de vencimiento anotada | I |
| 5.8 | Operación sin internet probada en el sitio: venta, cobro, inventario; factura en cola | I |
| 5.9 | Respaldo de energía del servidor y del equipo de red verificado | CL |
| 5.10 | **Paso obligatorio de despliegue (DEC-204, D-04 y D-05; IT-171).** Antes de encender `anticipos`, o junto con ello: agregar `ven.anticipo.autorizar` a las copias que ya existan de los roles Administrador de empresa, Gerente de sucursal y Supervisor. Un rol de origen no se asigna (DEC-080) y el arranque solo concede el permiso a los de origen: sin este paso las copias existentes no lo reciben. Evidencia: permisos de cada copia revisados. Recomendado: dejar apagado `core.autorizacion.autoautorizacion_permitida`, porque la concesión no tiene límite de importe y con el parámetro encendido quien pide la devolución podría autorizársela | I, CL |

## 6. Equipo del cliente

| # | Punto | Resp. |
|---|---|---|
| 6.1 | Impresora de comprobantes, lector y cajón probados con el equipo real | I |
| 6.2 | Terminales enroladas; tipos de terminal correctos | I |
| 6.3 | Navegadores en versión soportada | I |
| 6.4 | En E2: tabletas y cámara probadas en el taller, con la red inalámbrica del sitio | I |

## 7. Fiscal (entregas que incluyen FIS)

| # | Punto | Resp. |
|---|---|---|
| 7.1 | PAC contratado; credenciales de producción cargadas como secretos | D, I |
| 7.2 | Casos de certificación ejecutados en el ambiente de pruebas del PAC | T |
| 7.3 | El contador validó: datos del emisor, claves por concepto, factura individual, global, nota de crédito y cancelación | C |
| 7.4 | Certificados del emisor vigentes y fecha de vencimiento anotada | C, I |
| 7.5 | Primera factura real emitida y verificada por el contador | C |

## 8. Datos iniciales del cliente

| # | Punto | Resp. |
|---|---|---|
| 8.1 | Catálogo, precios y aplicaciones importados sin errores; muestra revisada por el cliente | CL |
| 8.2 | Clientes, proveedores y condiciones cargados | CL |
| 8.3 | Existencias de apertura cargadas; valuación inicial revisada | CL |
| 8.4 | Saldos iniciales de clientes a crédito cargados y conciliados | CL |
| 8.5 | Usuarios, roles, límites y parámetros configurados con valores del negocio, no de prueba | CL, I |
| 8.6 | Series de folios definidas | CL, I |
| 8.7 | En E2: servicios con precio y precio mínimo, técnicos, bahías, listas de verificación, garantías por defecto | CL |

## 9. Documentación y capacitación

| # | Punto | Resp. |
|---|---|---|
| 9.1 | Guía de instalación, de respaldo y restauración, y de actualización al día | I |
| 9.2 | Guía de usuario por rol para las funciones de la entrega | A |
| 9.3 | Procedimiento de operación ante caída del servidor (venta manual y captura posterior) entregado y explicado | I |
| 9.4 | Capacitación impartida por rol; el personal completó los ejercicios | I |
| 9.5 | Fichas de módulo, catálogo de API y ADR al día | A |
| 9.6 | Notas de la versión: qué incluye, qué no, pendientes conocidos | A |

## 10. Plataforma

| # | Punto | Resp. |
|---|---|---|
| 10.1 | Pruebas de arquitectura en verde: sin dependencias prohibidas; el núcleo no menciona el giro | T |
| 10.2 | Módulos no incluidos en la entrega deshabilitados; sus rutas y menús no disponibles | I |
| 10.3 | Los eventos de las operaciones de la entrega se escriben en la bandeja de salida | T |
| 10.4 | Versión del producto y de cada esquema de módulo registradas y visibles | T |

## 11. Aceptación

| # | Punto | Resp. |
|---|---|---|
| 11.1 | Periodo de operación exclusiva cumplido con el criterio de salida de la entrega (`09-testing/plan-pruebas.md` §3) | CL |
| 11.2 | Conteo de control al final del periodo: diferencias explicadas | CL |
| 11.3 | Cortes de caja del periodo cuadrados o con diferencias autorizadas | CL |
| 11.4 | Acta de aceptación firmada, con sus anexos | CL, D |
| 11.5 | Etiqueta de versión creada; artefactos de instalación archivados (ver «Cómo cumplir 11.5») | T |
| 11.6 | Registro de decisiones actualizado con la aceptación | D |

### Cómo cumplir 11.5 (IT-187)

1. Elegir el commit de `main` que se libera.
2. El responsable crea y empuja la etiqueta `v<versión>` sobre ese commit (por ejemplo `v1.2.3` o `v1.2.3-rc.1`; otra forma hace fallar la corrida). El flujo `liberacion` (`.github/workflows/liberacion.yml`) corre sobre ese commit el flujo `instalador` completo (Linux y Windows) y solo si queda en verde archiva esos mismos paquetes (IT-196). A mano (`workflow_dispatch`, con la versión sin la `v`) sirve de ensayo, y conviene hacer uno antes de la primera etiqueta; para cumplir el punto cuenta la corrida de la etiqueta.
3. Descargar de la corrida los artefactos `plataforma-<versión>-linux-x64` y `plataforma-<versión>-win-x64` y comprobar cada paquete con `sha256sum --check <paquete>.sha256` (en Windows, comparar con `Get-FileHash`).
4. Esos paquetes **no llevan los catálogos del SAT** y así no sirven para entregar una versión (`instalador/LEEME.md`). **Paso manual (DEC-212, N-05, opción A):** el responsable arma el paquete que se entrega desde la etiqueta, por sistema, con `refaccionarias-platform/instalador/comun/empaquetar.sh --rid linux-x64 --version <versión> --salida <carpeta> --catalogos <catalogos-sat.zip>` (y lo mismo con `--rid win-x64`). El ZIP de catálogos es el que produce `src/backend/herramientas-ci/catalogos-sat` desde la publicación vigente del SAT; no está en el repositorio. Comprobar que el paquete trae `catalogos/catalogos-sat.zip` y que, al instalarlo en un equipo de prueba, el instalador dice «Catálogos del SAT al día». Es ese paquete, con su `.sha256`, el que se archiva y se instala. Un lugar fijo de donde el flujo tome los catálogos queda para cuando haya liberaciones frecuentes (DEC-212).
5. GitHub borra los artefactos a los 90 días y el flujo no publica una versión (release): guardar los paquetes y sus sumas en un almacenamiento permanente fuera del repositorio.
6. Evidencia: etiqueta, commit, enlace de la corrida, sumas SHA-256 de lo archivado y lugar del archivo (sin datos del cliente: el repositorio es público).

## 12. Después de liberar

| # | Punto | Resp. |
|---|---|---|
| 12.1 | Seguimiento diario la primera semana: respaldos, alertas, cola de timbrado, saldos | I |
| 12.2 | Defectos reportados clasificados y enlazados a historia y especificación | A |
| 12.3 | Revisión de lo aprendido: qué especificaciones tuvieron más cambios y por qué | D, T |

## Uso para una versión de corrección

Aplican como mínimo: 2.1, 2.2, 2.4, 2.8, 3.3, 4.1, 4.2, 4.5, 5.4, 5.10 (si no se ha hecho), 9.6, 10.1 y 11.5.
