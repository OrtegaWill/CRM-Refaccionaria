# Plan de pruebas

Fase 5 — 2026-11-29 — Estado: PROPUESTO

Sin fechas: sigue las etapas de `07-backlog/roadmap.md`. Las pruebas de cada etapa se escriben dentro de ella, no después.

## 1. Alcance por etapa

| Etapa | Qué queda probado al terminar | Criterio de salida |
|---|---|---|
| 1 Cimientos | Pruebas de arquitectura activas; plantillas de aislamiento, permiso, idempotencia, bitácora y evento; sesión, roles, autorizaciones, folios en concurrencia, módulos, terminales; migraciones; primera prueba de respaldo y restauración | AC-CORE-01 a 08, AC-SYN-01 a 03, PS-01 a PS-10 en verde |
| 2 Maestros | Terceros sin duplicados; precios con vigencia; importaciones todo o nada; normalización, compatibilidad y búsqueda con el catálogo real; rendimiento de búsqueda | AC-TER-01, AC-CAT-01, 02, AC-AUT-01 a 04; NFR-REN-01 |
| 3 Inventario y compras | Invariantes de inventario con pruebas de propiedad; concurrencia sobre saldos; reservas; costo; conteo, ajuste, traspaso; recepción | AC-INV-01 a 09, AC-COM-01; PI-INV-01 |
| 4 Venta, caja y crédito | Algoritmo de precio con tabla de casos; venta atómica con fallas inyectadas; cobro, corte; cancelación y devolución; crédito | AC-VEN-01 a 09, AC-POS-01 a 03, AC-FIN-01 a 03; PI-COM-01 de extremo a extremo |
| 5 Fiscal, seguimiento y reportes | Facturación con adaptador simulado y certificación en el ambiente del PAC; CRM sin dependencias; reportes contra datos conocidos; rendimiento con volumen; instalación en equipo limpio | AC-FIS-01 a 03, AC-CRM-01 a 03; NFR-REN-01 a 04, 06, 07; lista de liberación de E1 |
| 6 Taller | Máquina de estados completa; autorización y reserva; entrega, devolución y exceso; cierre con condiciones; documento único; cobro sin inventario; entrega; tablero | AC-TAL-01 a 22, AC-VEN-10, AC-TER-02; PI-TAL-01 a PI-TAL-05; lista de liberación de E2 |
| 7 Primera versión comercial | Sincronización: 72 horas sin conexión, reenvíos, versiones de evento, cola de revisión, aislamiento entre organizaciones en el central | NFR-SIN-01 a 03, NFR-ESC-03, 04 |

## 2. Entornos

| Entorno | Para qué | Datos |
|---|---|---|
| Local del programador | Unitarias, arquitectura, integración | Conjunto mínimo |
| Integración continua | Todo lo automático en cada cambio | Mínimo y, a diario, de volumen |
| De pruebas | Extremo a extremo, exploratorias, demostración al dueño del producto | De demostración |
| Preproducción del cliente | Instalación, carga inicial, capacitación, aceptación | Reales del cliente, bajo su control |
| Producción | Verificación posterior al despliegue | Reales |

Preproducción y producción están en equipos del cliente; sus datos no se copian a ningún otro entorno.

## 3. Validación con el cliente por entrega

### Entrega 1

| Paso | Qué hace el cliente | Evidencia |
|---|---|---|
| Carga inicial | Entrega y revisa productos, precios, clientes, existencias | Reporte de importación sin errores; valuación inicial revisada |
| Operación en paralelo | Unos días con el sistema junto a su forma actual | Diferencias registradas y resueltas |
| Operación exclusiva | Dos semanas vendiendo, facturando y cuadrando inventario solo con el sistema [D-02 §10] | Cortes diarios, conteo de control, facturas emitidas |
| Aceptación | Firma del acta [D-13] | Acta |

### Entrega 2

| Paso | Qué hace el cliente | Evidencia |
|---|---|---|
| Configuración | Servicios, técnicos, bahías, listas de verificación | Catálogos revisados |
| Órdenes piloto | Diez órdenes reales de extremo a extremo, incluidas una con autorización parcial, una con trabajo adicional y una con devolución de pieza | Para cada una: las cuatro cantidades por línea coinciden con lo ocurrido; inventario y caja cuadran |
| Operación exclusiva | Periodo acordado con todas las órdenes en el sistema | Tablero al día; conteo de control de refacciones |
| Aceptación | Firma del acta | Acta |

El número de órdenes piloto y la duración son propuestas a acordar con el cliente.

## 4. Riesgos de prueba

| Riesgo | Mitigación |
|---|---|
| Sin PAC no hay certificación fiscal | Adaptador simulado para avanzar; la aceptación de lo fiscal espera al PAC |
| Periféricos reales distintos de los de prueba | Prueba de impresión y cajón con el equipo del cliente en la Etapa 4, no al final |
| Datos del cliente con problemas de calidad | Importación con simulación y reporte por fila desde la Etapa 2 |
| Pruebas de concurrencia inestables | Corren a diario, con repetición alta y semilla registrada para reproducir |
| El taller se valida con supuestos no confirmados | Las preguntas al negocio se responden antes de la Etapa 6; las historias afectadas no entran sin respuesta (Definition of Ready) |

## 5. Gestión de defectos

| Gravedad | Definición | Tratamiento |
|---|---|---|
| Crítica | Pérdida o corrupción de datos; inventario, dinero o folios incorrectos; acceso indebido; factura duplicada | Detiene la liberación; se corrige antes que cualquier otra cosa |
| Alta | Un flujo de la entrega no puede completarse | Se corrige dentro de la entrega |
| Media | Hay alternativa razonable | Se planea |
| Baja | Presentación, texto | Se acumula |

Todo defecto se enlaza a la historia, a la especificación y a la prueba que lo reproduce.

## 6. Métricas

- Criterios de aceptación de la entrega con prueba automática en verde: 100 %.
- Reglas de negocio de la entrega con prueba: 100 %.
- Defectos críticos y altos abiertos al liberar: 0.
- Requisitos de la entrega sin prueba en la matriz de trazabilidad: 0.
- Tiempo del conjunto de pruebas de cada cambio: 15 minutos o menos; lo que no cabe, corre a diario.
