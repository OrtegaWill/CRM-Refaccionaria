# Arquitectura local-first y operación sin conexión

Fase 3 — 2026-11-29 — Estado: línea base (DEC-056); DEC-001 y DEC-038 confirmados; ADR-012 aceptado (DEC-059)

## 1. Principio

La sucursal es autosuficiente. Todo lo que necesita para vender, cobrar, mover inventario y atender el taller está en su servidor. Internet sirve para tres cosas: timbrar, sincronizar con el nivel central y respaldar fuera.

## 2. Niveles de operación sin conexión

| Nivel | Qué falla | Qué sigue funcionando | Entrega | Estado |
|---|---|---|---|---|
| 1 | Internet | Todo, salvo lo que exige un tercero: el timbrado se encola, la sincronización se acumula, la copia externa se difiere | E1 | Comprometido |
| 2 | El servidor de la sucursal o la red local | Venta de contado en la terminal, con folio provisional y existencia no garantizada | V2 | Diseñado en líneas generales; no comprometido |
| 3 | El servidor de la sucursal, con internet disponible | Operación contra el nivel central ("modo emergencia") | — | Fuera del producto comprometido (C-05) |

Por qué no se compromete el nivel 3: exigiría que el nivel central tuviera el detalle completo y actual de la sucursal y pudiera emitir folios y mover existencias en su nombre. Dos fuentes de verdad para la misma existencia contradicen la regla de dueño del dato (BR-SYN-005). La continuidad ante la caída del servidor se cubre con recuperación rápida (sección 5).

## 3. Comportamiento en nivel 1

| Función | Sin internet | Al volver |
|---|---|---|
| Venta, cobro, corte | Normal | — |
| Inventario, compras, taller | Normal | — |
| Factura | Se solicita y queda en cola; el cliente recibe su comprobante de venta | Timbrado en orden; envío al cliente |
| Pago con tarjeta | La terminal bancaria es independiente; se captura la referencia | — |
| Sincronización (V1) | Los eventos se acumulan en la bandeja de salida | Envío en orden |
| Existencia de otras sucursales (V1) | Se muestra el último dato conocido con su antigüedad | Se actualiza |
| Catálogo y precios del central (V1) | Sigue la última versión recibida | Se descarga la nueva |
| Respaldo externo | Se difiere; el respaldo local continúa | Se sube |

La terminal muestra dos indicadores: conexión con el servidor de la sucursal y conexión de la sucursal con internet (FR-SYN-005).

## 4. La terminal

- Es un navegador con la aplicación web. La parte "progresiva" guarda en caché los archivos de la aplicación para abrir rápido y tolerar microcortes; **no** guarda datos de negocio en E1 ni E2.
- Toda escritura lleva una clave de idempotencia generada en la terminal. Si la respuesta no llega, la terminal reintenta con la misma clave; el servidor devuelve el resultado ya registrado (NFR-OFF-03).
- Si se pierde el servidor de la sucursal, la terminal lo indica y no permite capturar operaciones nuevas. Lo que estaba en pantalla sin confirmar se conserva en la memoria de la sesión para reintentar.

Motivo de no dar a la terminal un almacén local en las primeras entregas: una terminal que vende sola necesita existencias, precios, folios y reglas de crédito propios; es una segunda sucursal en miniatura con su propia sincronización. Es el nivel 2 y se pospone hasta tener probada la sincronización entre sucursal y central.

## 5. Continuidad ante la falla del servidor de sucursal

| Medida | Meta provisional |
|---|---|
| Respaldo completo diario e incremental cada hora en horario de operación | Pérdida máxima de 1 hora (NFR-RES-03) |
| Copia del respaldo en un segundo equipo de la sucursal y fuera de ella | NFR-RES-02 |
| Procedimiento de restauración en equipo de reemplazo, probado antes de cada liberación | Recuperación en 4 horas (NFR-RES-04) |
| Verificación de saldos y de folios después de restaurar | Antes de reabrir la operación |
| Venta manual en papel durante la caída, con captura posterior como ventas con fecha real y marca "captura diferida" | Procedimiento operativo; PROPUESTO |

Las metas dependen de DP-23. Si el negocio exige una pérdida menor, la mejora natural es una réplica local en un segundo equipo, sin cambiar la arquitectura.

## 6. Nivel 2 en líneas generales (V2)

Se documenta para comprobar que la arquitectura no lo impide.

- La terminal recibe por adelantado: catálogo y precios vigentes, un bloque de folios provisionales y el último saldo conocido.
- Vende solo de contado; no valida crédito ni garantiza existencia.
- Cada venta nace con identificador global y folio provisional (BR-SYN-006).
- Al volver el servidor, la terminal envía sus ventas como eventos; el servidor les asigna folio definitivo, registra las salidas (que pueden dejar existencia negativa, a regularizar) y timbra una sola vez.

## 7. Instalación y actualización

| Tema | Diseño |
|---|---|
| Instalación | Paquete único: servidor, base, aplicación web, tareas; guion repetible; certificado local |
| Primera configuración | Asistente: organización, empresa, sucursal, administrador, series, enrolamiento de la primera terminal — todo local (FR-SYN-002) |
| Actualización | Respaldo automático, detención, migraciones, arranque, verificación de salud; vuelta atrás restaurando el respaldo |
| Versión | Visible en la terminal y reportada al central en V1 |
| Reloj | El servidor de la sucursal es la referencia de hora; las terminales no fechan operaciones |

## 8. Riesgos propios

| Riesgo | Mitigación |
|---|---|
| Servidor sin respaldo de energía | Requisito de instalación |
| Nadie revisa los respaldos | Alerta visible al administrador y, en V1, al central |
| Disco lleno por fotografías del taller | Compresión al subir, límite de tamaño, alerta al 85 % |
| Certificado local vencido | Alerta 30 días antes |
