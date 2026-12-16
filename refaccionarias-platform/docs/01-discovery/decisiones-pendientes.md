# Decisiones pendientes

Fase 1 — 2026-11-29

Cada decisión trae una recomendación del equipo de análisis para que pueda resolverse con un "sí" o una corrección. Ninguna recomendación se da por aceptada.

> **Actualización del 2026-11-29.** La Fase 1 fue aprobada sin responder estas decisiones una por una. Para continuar, las recomendaciones se adoptaron como supuestos de trabajo (estado PROPUESTO), registrados como DEC-035 a DEC-055 en `00-governance/registro-decisiones.md` §5. Este documento conserva la lista original: las decisiones siguen pendientes de confirmación.

- **Bloquea**: la fase que no puede cerrarse sin esta decisión.
- Las decisiones A deben resolverse para aprobar la Fase 1 e iniciar la Fase 2.

## A. Críticas — condicionan todo lo demás

| ID | Decisión | Opciones | Recomendación | Bloquea |
|---|---|---|---|---|
| DP-01 | ¿Cómo convive este expediente de ingeniería con el compromiso vigente con el cliente (Fase 1 comercial, sprint del 26 nov al 9 dic, pagos por aceptación)? | (a) Replanificar con el cliente y hacer las cinco fases completas antes de programar. (b) Mantener el alcance de la Fase 1 comercial y hacer la ingeniería por módulos, en el orden P0 → P1 → P2, con aprobaciones cortas. (c) Dos carriles separados | **(b)**. Conserva el compromiso y el método: se especifica y aprueba un módulo, se construye, y mientras tanto se especifica el siguiente. La arquitectura general y el modelo conceptual sí se aprueban completos antes del primer código | Fase 2 |
| DP-02 | ¿El taller forma parte del MVP o es una segunda entrega? | (a) Un MVP con los dos flujos de D-15 §8. (b) Entrega 1: flujo comercial; Entrega 2: flujo de taller. (c) Taller primero | **(b)**. El taller depende de clientes, catálogo, inventario, ventas y caja; no puede validarse antes que ellos. La Entrega 1 debe dejar listo en el modelo lo que el taller necesitará (servicios en el catálogo, reservas por documento de origen, líneas sin movimiento de inventario) | Fase 2 |
| DP-03 | ¿Se mantiene el portal central en Laravel? | (a) Laravel para el portal y ASP.NET Core para sucursal y central. (b) Un solo stack: ASP.NET Core + Angular en sucursal y en central | **(b)**. D-15 ya no menciona Laravel y D-02 exige el mismo esquema en ambos lados. Si hay una razón comercial para Laravel (hosting ya contratado, experiencia del equipo), conviene conocerla | Fase 3 |
| DP-05 | ¿Qué nivel de operación sin conexión se compromete y cuándo? | Nivel 1: sin internet, con LAN y servidor local. Nivel 2: terminal sin servidor local. Nivel 3: modo emergencia contra el central | Nivel 1 desde la Entrega 1 (es inherente a la arquitectura). Niveles 2 y 3 fuera del MVP; el 3 solo después de probar la sincronización. El enrolamiento de dispositivos debe funcionar en el servidor local sin portal central | Fase 2 (NFR) y Fase 3 |
| DP-06 | Aportar los documentos faltantes o declararlos sin vigencia: FRD (X-01), backlog E0–E7 (X-02), plan de sprint (X-03), propuesta comercial (X-04), especificaciones 01 a 06 (X-05 a X-07) | — | Aportarlos. Sin el FRD no se puede verificar el texto de las 28 reglas; sin la propuesta no se sabe qué se prometió sobre el taller | Fase 2 |
| DP-07 | ¿Qué es una "empresa" en la plataforma? | (a) Empresa = cliente que licencia el sistema = una razón social. (b) Dos niveles: organización licenciataria → empresas (razones sociales) → sucursales | **(b)**. Permite un grupo con varias razones sociales y una instalación central con varios clientes, sin rehacer el aislamiento. Cuesta una columna y un nivel de permisos | Fase 3 (modelo de datos) |
| DP-08 | Datos reales del primer escenario | — | Responder: número de sucursales y terminales al arranque; cajas frente a puntos de mostrador y quién cobra; si hay taller hoy, con cuántas bahías y mecánicos; qué unidades atiende; volumen del catálogo. Ver también las diez preguntas de `analisis-taller.md` §9 | Fase 2 |

## B. Altas — condicionan el modelo de datos o el alcance de la primera entrega

| ID | Decisión | Recomendación | Bloquea |
|---|---|---|---|
| DP-04 | MySQL o MariaDB | Elegir uno y fijar la versión. Sin más datos, MySQL 8, que es lo que dicen D-01, D-04 y D-15 | Fase 3 |
| DP-09 | Profundidad del CRM | Entregas 1 y 2: contactos, notas, actividades y recordatorios, seguimiento de cotizaciones y de presupuestos, vista única del cliente. Primera versión comercial: prospectos, oportunidades, embudo, segmentación e indicadores | Fase 2 |
| DP-10 | Venta en negativo | Parámetro por sucursal, apagado por defecto; exige permiso y registro; la regularización ocurre al registrar la entrada que cubre el faltante | Fase 2 |
| DP-11 | Método de costeo | Confirmar promedio ponderado por empresa y sucursal | Fase 2 |
| DP-12 | Crédito a clientes en la Entrega 1 | Incluir venta a crédito con límite y saldo, y abonos. Antigüedad de saldos y cobranza después. Si la propuesta comercial lo excluye de la Fase 1, respetarla | Fase 2 |
| DP-13 | Cotizaciones en la Entrega 1 | Incluir cotización con folio, vigencia y conversión a venta. WhatsApp y pedidos después | Fase 2 |
| DP-14 | Compras en la Entrega 1 | Compra directa con recepción total o parcial y devolución a proveedor. Solicitudes, cotizaciones de proveedor, órdenes con autorización y cuentas por pagar después | Fase 2 |
| DP-15 | PAC | Elegirlo antes de especificar el módulo fiscal | Especificación de FIS |
| DP-16 | Fuente del catálogo y regiones | Arrancar con el catálogo propio del cliente en las plantillas existentes; región MX; catálogo licenciado como integración futura | Especificación de AUT |
| DP-18 | Momento de la salida de inventario en el taller | Reserva al autorizar, salida al entregar al técnico, sin movimiento al cobrar (`analisis-taller.md` §4) | Fase 2 (taller) |
| DP-19 | Momento en que la orden genera el documento comercial | Al cierre técnico; los anticipos son documentos previos que se aplican después | Fase 2 (taller) |
| DP-22 | Nivel de clientes, proveedores, usuarios y precios | Clientes, proveedores, catálogo comercial y listas de precios a nivel empresa; existencias, cajas, folios y documentos a nivel sucursal; los usuarios pertenecen a la empresa y se asignan a sucursales | Fase 3 |

## C. Medias — se pueden resolver durante la Fase 2

| ID | Decisión | Recomendación |
|---|---|---|
| DP-17 | Nómina y contabilidad: ¿siguen en el mapa del producto? | Sí, como módulos futuros independientes; fuera de las primeras entregas |
| DP-20 | Devoluciones y garantías de mostrador: alcance de "2 semanas" | Precisar: plazo, condición del producto, eléctricos, quién autoriza, reembolso o nota de crédito |
| DP-21 | Catálogo de roles | Roles configurables; semilla que una las tres listas y agregue asesor de servicio, jefe de taller y mecánico |
| DP-23 | RPO y RTO del servidor local; retención de respaldos | Definir con el cliente. Propuesta inicial para discutir: perder como máximo una hora de operación y recuperar en menos de cuatro horas |
| DP-24 | Formas de pago y terminales bancarias | Catálogo configurable; terminal bancaria sin integración (captura de referencia) en la Entrega 1 |
| DP-25 | Vigencia de apartados y de cotizaciones | Parámetros por empresa |
| DP-26 | ~~Porcentajes de descuento por tipo de cliente~~ (se configuran por cliente, DEC-285), tope por rol y margen mínimo | Datos de configuración que debe dar el cliente; no son requisito de diseño |
| DP-27 | Modelo comercial y licenciamiento de la plataforma | Definir antes de la primera versión comercial; no bloquea las primeras entregas |
| DP-28 | Nombre del producto y del repositorio | "refaccionarias-platform" contradice un núcleo independiente del giro. Elegir un nombre neutro cuando convenga |
| DP-29 | Reglas de comisión a mecánicos | Recabar con el negocio; posterior a la primera entrega de taller |
| DP-31 | M-14 y Mercado Libre | Confirmar contra el FRD si el módulo existe |
| DP-32 | Integración de la estrategia de 4 agentes con el flujo SDD | Compatibles: la especificación aprobada reemplaza a la historia del backlog como entrada de la ficha de iteración. Se detalla en la Fase 5 |
| DP-33 | Limpieza del repositorio | Eliminar `__MACOSX/` y `.DS_Store`, agregarlos a `.gitignore`, guardar el prompt maestro en `docs/00-governance/` y decidir si `CRM-Refaccionaria-arranque/` se conserva como archivo histórico |

## D. Resumen

- 7 decisiones críticas, 12 altas y 13 medias.
- Para aprobar la Fase 1 basta resolver el bloque A. El bloque B puede resolverse aceptando las recomendaciones en conjunto y corrigiendo las excepciones.
