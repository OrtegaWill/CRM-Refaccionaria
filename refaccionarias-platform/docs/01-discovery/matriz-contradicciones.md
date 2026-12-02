# Matriz de contradicciones

Fase 1 — 2026-11-29

Severidad: **Crítica** = condiciona la Fase 2 o la arquitectura; **Alta** = condiciona el modelo de datos o el alcance del MVP; **Media** = se resuelve con una decisión puntual; **Baja** = defecto documental.

Ninguna contradicción fue resuelta por el equipo de análisis. La columna "Recomendación" es PROPUESTA; la decisión se toma en la DP indicada.

## 1. Producto, alcance y calendario

| ID | Tema | Posición A | Posición B | Severidad | Recomendación | DP |
|---|---|---|---|---|---|---|
| C-06 | Taller en el primer alcance | D-02 §2, §10: taller es "Posterior — Fase 2", ola P4, fuera de la primera versión. D-04: MVP = catálogo + POS + inventario + CFDI | D-15 §3.3, §8: el taller es obligatorio en el primer escenario y el MVP debe validar su flujo completo | **Crítica** | Dos entregas sobre un mismo diseño: primero el flujo comercial, después el taller, con el modelo de datos preparado para el taller desde la primera | DP-02 |
| C-32 | Calendario | D-03: sprint de 14 días (26 nov – 9 dic) para la Fase 1 comercial, con pago contra aceptación | D-15 §7, §9: cinco fases con aprobación entre cada una y prohibición de programar antes de aprobar especificaciones | **Crítica** | Decidir si el compromiso con el cliente se replanifica o si la ingeniería se acota al alcance de la Fase 1 comercial y avanza por módulos | DP-01 |
| C-27 | Identidad del producto | D-01, D-02, D-04: sistema para refaccionarias; las reglas del giro están en el primer nivel | D-15 §2: plataforma con núcleo que no conoce el giro | Alta | Separar núcleo, módulos generales y extensión automotriz sin cambiar las reglas existentes | — (resuelto por DEC-030; falta ejecutarlo) |
| C-16 | Nombres de fases | D-01 §14: fases 0–5. D-02: olas P0–P6 y "Fase 2 taller". D-03: fases comerciales 1–3 y épicas E0–E7 | D-15: cinco fases de ingeniería | Media | Reservar "Fase" para la ingeniería (D-15), "Entrega" para versiones del producto y "Etapa comercial" para el contrato | DP-01 |
| C-11 | Nómina y recursos humanos | D-01 §1 y D-02 §6, §9: se incluye | D-02 §10: fuera de la primera versión. D-15: no la menciona en ningún módulo | Media | Mantenerla en el mapa como módulo futuro independiente | DP-17 |
| C-12 | Contabilidad | D-02: M-22 "contabilidad general" y M-15 "contabilidad automática básica" (duplicado) | D-04 y D-15 §I: no asumir contabilidad completa | Baja | Un solo módulo contable futuro; el MVP solo deja eventos financieros trazables | DP-17 |
| C-24 | Mercado Libre y M-14 | D-05 RN-19, RN-20: Mercado Libre como canal. D-02 §11 cita M-14 | D-02 no define M-14; M-23 habla de WooCommerce y "marketplaces" | Baja | Aclarar si M-14 existe en el FRD | DP-31 |

## 2. Arquitectura y tecnología

| ID | Tema | Posición A | Posición B | Severidad | Recomendación | DP |
|---|---|---|---|---|---|---|
| C-01 | Tecnología de los servicios centrales | D-01 §4: portal y API central en Laravel + PHP, "arquitectura acordada" | D-02 §7: portal Laravel y servidor central en ASP.NET Core. D-15 §4: solo Angular + ASP.NET Core; no menciona Laravel | **Crítica** | Un solo stack: el mismo backend ASP.NET Core y el mismo frontend Angular desplegados en modo central. D-02 §12.4 ya exige "el mismo esquema" en local y central; mantener dos implementaciones de las mismas reglas en dos lenguajes duplica costo y riesgo | DP-03 |
| C-02 | Motor de base de datos | MySQL: D-01, D-04, D-15 | MariaDB: D-02 §7, §12, §13; D-05; D-08 | Alta | Elegir uno antes del modelo físico. Divergen en JSON, secuencias, funciones de ventana y optimizador | DP-04 |
| C-04 | Operación sin internet en la primera versión | D-01 §3, §5.1: local-first obligatorio desde la primera etapa. D-04: "debe funcionar sin internet" | D-02 §1, §2: "vender sin internet (posterior)"; M-16 es ola P3 | Alta | Distinguir dos niveles: (a) sin internet con servidor local — inherente a la arquitectura y parte de la primera entrega; (b) terminal sin servidor local — posterior u opcional | DP-05 |
| C-30 | Folio provisional offline | D-02 §4.4, RN-23: folio provisional reconciliable | D-01: con API y base local, el folio definitivo se asigna localmente sin internet | Media | El folio provisional solo es necesario en el nivel (b) o en modo emergencia | DP-05 |
| C-05 | Modo emergencia | D-01 §4.2: lo atiende el portal Laravel en hosting compartido. D-02 §13.5: lo atiende el API del servidor central escribiendo en la base central | D-01 §5.3 y §17: no prometer continuidad ante la caída del servidor local hasta implementarla y probarla; D-01 §16 lo deja pendiente | **Crítica** | No comprometerlo en el MVP. Requiere sincronización madura; con operaciones locales sin sincronizar puede duplicar folios y vender existencia inexistente | DP-05 |
| C-17 | Alta de dispositivos | D-02 §14.1: dispositivos y enrolamiento en la ola P0 | D-02 §13.2, §13.6: el dispositivo se crea en el portal central y "solo el portal central" puede darlo de alta; el portal es ola P5 | Alta | El enrolamiento debe poder hacerse en el servidor local; el central lo administrará cuando exista | DP-05 |
| C-07 | Número de sucursales | D-01 §2: 5 sucursales y 10 cajas de inicio | D-02 §12.1: El cliente tiene 1 hoy; MVP de 1 sucursal. D-01 §18: "8 dispositivos" | Media | Dimensionar con datos reales del cliente | DP-08 |
| C-28 | Nivel de propiedad de clientes y proveedores | D-02 §12.2: `SucursalId` en clientes, proveedores y usuarios | D-02 §12.3: clientes y proveedores son "por empresa". D-01 §16: crédito compartido por empresa | Alta | Maestros a nivel empresa; `SucursalId` solo en documentos de operación | DP-22 |

## 3. Reglas de negocio

| ID | Tema | Posición A | Posición B | Severidad | Recomendación | DP |
|---|---|---|---|---|---|---|
| C-03 | Venta en negativo | D-01 §7.5: "se permiten" y se ajusta al ingresar existencia | D-02 §3.6, RN-16: prohibida por defecto, excepción con permiso y registro. D-01 §15.3: no sin regla y autorización. D-01 §16: por parámetro si se confirmó la existencia física | Alta | Las tres últimas son compatibles: parámetro por empresa o sucursal, apagado por defecto, con permiso y registro. Falta definir cómo se regulariza el saldo negativo | DP-10 |
| C-09 | Método de costeo | D-01 §16: promedio ponderado | D-02 §3.7: "costo promedio o último costo por empresa". D-05 §6: "promedio ponderado o FIFO — por definir" | Alta | Confirmar promedio ponderado; es el único que no exige capas de costo | DP-11 |
| C-22 | Momento en que la refacción de una orden sale del inventario | D-02 §3.7: "reservar o descargar al agregarla a la orden" | D-02 §3.7: "descontar al autorizarse o al cerrar la orden". D-02 §3.6: el POS "descuenta inventario al momento del cobro" y también cobra órdenes de servicio | **Crítica** | Reservar al autorizar el presupuesto, dar salida al entregar la refacción al técnico, y que el cobro de la orden no genere movimiento. Ver `analisis-taller.md` §4 | DP-18 |
| C-23 | Cierre de la orden de servicio | D-02 §5.1: "cerrar la orden: cobro, facturación e historial" como un solo paso | D-15: orden de servicio, consumo y documento comercial son tres conceptos distintos; hay control de calidad antes del cierre | Alta | Separar cierre técnico, generación del documento comercial y entrega | DP-19 |
| C-13 | Crédito en el primer alcance | D-02 §3.10: cliente de crédito y líneas de crédito dentro de M-18 (MVP). D-01 §8.4: crédito en el POS | D-03 §3: "crédito" entre lo que no es Fase 1 | Alta | Decidir; afecta el flujo 2 de D-15 §8 ("registrar pago o saldo pendiente") | DP-12 |
| C-14 | Cotizaciones | D-02 §1: cotizar es función del sistema; tecla rápida en el POS; la ficha "deriva a cotización" | D-02: el único módulo de cotización es M-08 "por WhatsApp", posterior | Alta | Cotización como función propia de ventas, independiente de WhatsApp | DP-13 |
| C-15 | Compras | D-01 §7.4, §14: compras completas en la Fase 1 | D-02: solo "alta de proveedores" y "registrar compra" dentro de inventario | Alta | Módulo de compras propio; en la primera entrega compra directa y recepción, el resto después | DP-14 |
| C-08 | Estados del traspaso | D-01 §7.5: siete estados | D-02 §3.7: tres. D-05 §6: seis | Media | Definir la máquina de estados en la Fase 2 con los de D-05 como base | Fase 2 |
| C-10 | Catálogo de roles | D-01 §6.3: ocho roles, sin vendedor | D-02 §3.10: cajero, vendedor, almacenista, administrador. D-02 §7.2: ocho, con "dueño". Ninguno incluye asesor de servicio, jefe de taller ni mecánico | Media | Roles como datos configurables con un conjunto semilla | DP-21 |
| C-19 | Fuente del catálogo | D-01 §16: "inventario local" | D-06 §2: por definir (licencia tipo TecDoc o mapeos propios). D-02 §12.3: "catálogo OEM / TecDoc" | Media | Arrancar con el catálogo propio del cliente; el catálogo licenciado es integración futura | DP-16 |
| C-18 | Regiones del catálogo | D-02 §3.1: región MX | D-06 §3: MX/USA/CA, Europa, Asia, Todas | Baja | Dato configurable | DP-16 |
| C-21 | Medios de pago | D-02 §3.6: efectivo, tarjeta, transferencia, mixto | D-05 §7: efectivo, tarjeta o mixto. D-01 §8.4 agrega parcial y crédito | Baja | Catálogo configurable de formas de pago | DP-24 |
| C-25 | Numeración de reglas | D-04 punto 11 cita RN-05 y RN-06 para la fuente única de existencia | D-05: esa regla es RN-19 | Baja | Verificar contra el FRD | DP-06 |

## 4. Lectura de conjunto

1. Las contradicciones críticas son cinco: C-06, C-32, C-01, C-05 y C-22. Las dos primeras son de negocio y calendario; las otras tres son de diseño y tienen recomendación técnica clara.
2. Varias contradicciones nacen de que D-02 recorta D-01 sin declararlo (C-13, C-14, C-15). No se trata de requisitos descartados sino de requisitos sin módulo asignado.
3. Ninguna contradicción afecta a los principios de integridad (DEC-005, DEC-020) ni a las reglas del catálogo, que son consistentes en todas las fuentes.
