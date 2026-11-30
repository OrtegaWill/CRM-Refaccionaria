# Diagnóstico actual

Fase 1 — 2026-11-29

## 1. Resumen

El proyecto está en etapa de definición: hay requisitos y reglas escritos con buen nivel de detalle para una **refaccionaria**, un método de trabajo con agentes y un compromiso comercial con un cliente, pero **ningún código, modelo de datos ni contrato de API en el repositorio**. La directriz del 29 de noviembre (D-15) cambia el producto de "sistema para refaccionarias" a "plataforma ERP + CRM con refaccionaria y taller como primer escenario". Ese cambio es compatible con casi todo lo ya definido, pero choca con el alcance y el calendario del MVP ya pactado, y deja al descubierto tres áreas casi sin definir: el núcleo independiente del giro, el CRM y el taller como subsistema.

## 2. Estado por área

| Área | Qué existe | Madurez | Observación |
|---|---|---|---|
| Visión del producto | Dos visiones: sistema vertical para refaccionarias (D-01, D-02) y plataforma ERP + CRM (D-15) | Media | La segunda engloba a la primera; falta alinear alcance y calendario (DP-01, DP-02) |
| Catálogo de autopartes y compatibilidad | M-02 a M-06 detallados; reglas RN-01 a RN-04 y RN-24; entidades nombradas en D-06 | **Alta** | Es lo mejor definido. Es 100 % específico del giro automotriz |
| Punto de venta y caja | D-01 §8, M-10; descuentos decididos; cortes, devoluciones, folios | **Alta** | Faltan medios de pago concretos, porcentajes y márgenes (DP-24, DP-26) |
| Inventario | D-01 §7.5–7.6, M-11; append-only, saldos, toma física, traspasos | **Alta** | Tres versiones de los estados de traspaso (C-08); costeo en disputa (C-09) |
| Facturación CFDI 4.0 | M-12 y D-07 completos a nivel de reglas | Alta en reglas, nula en integración | PAC sin definir (DP-15) |
| Compras y proveedores | Completos en D-01 §7.3–7.4; reducidos a 2 líneas dentro de M-11 en D-02 | Media | Riesgo de pérdida funcional (C-15) |
| Cotizaciones, pedidos y reservas | D-01 §7.8 y §8.6; en D-02 solo existen ligados a WhatsApp (M-08) | Media | Sin módulo propio en el MVP (C-14) |
| Cuentas por cobrar y crédito | D-01 §7.9; M-18 lo incluye; D-03 lo excluye de la Fase 1 | Media | Contradicción de alcance (C-13) |
| Cuentas por pagar, tesorería | D-01 §7.9 y §7.11 | Baja | Sin módulo en D-02 salvo contabilidad (M-22) |
| Clientes | Datos, tipos, descuentos, vehículos, historial | Media | No existe una entidad común cliente/proveedor; nivel empresa o sucursal sin decidir (C-28) |
| CRM | Una línea: "notas comerciales y seguimiento" (D-01 §7.7) | **Muy baja** | Prospectos, oportunidades, actividades y embudos no existen en ninguna fuente |
| Taller | M-19, M-20, M-21: 55 opciones de funcionalidad tomadas de SIRE ERP | Media en amplitud, **baja en profundidad** | Sin ciclo de vida formal, sin reglas, sin agenda, sin control de calidad, sin separación OS / consumo / cobro. Ver `analisis-taller.md` |
| Seguridad, usuarios y permisos | D-01 §6.3, M-18, D-02 §13 | Media | Tres catálogos de roles distintos (C-10); ninguno incluye roles de taller |
| Multi-empresa y multi-sucursal | D-02 §12 | Media | "Empresa" mezcla inquilino y razón social (DP-07) |
| Dispositivos y enrolamiento | D-02 §13 | Alta en diseño | Depende del portal central, que está en la ola P5 (C-17) |
| Sincronización | D-01 §10, D-02 §7.8 | Media en principios, nula en diseño | Bien orientada (Outbox/Inbox, propiedad del dato) |
| Portal central | D-01 §6, M-26 | Media | Tecnología en disputa (C-01) |
| Modo emergencia | D-02 §12.4 y §13.5 | Baja | Dos versiones incompatibles y una advertencia de no prometerlo (C-05) |
| Requisitos no funcionales | D-01 §11 | Media | Sin indicadores medibles; RPO y RTO pendientes |
| Reportes | D-01 §7.13, M-17 | Media | Lista de reportes sin definición de fórmulas |
| Contabilidad, nómina, e-commerce, app móvil, WhatsApp, IA, partes usadas | M-09, M-13, M-22 a M-25, D-02 §9 | Baja (listas de deseos) | Posteriores; deben conservarse en el mapa del producto |
| Modelo de datos | Lista de entidades en D-01 §12 y nombres de tablas sueltos en D-05 a D-07 | Baja en el repositorio | Existe un modelo previo (X-05) que no tenemos |
| Método de trabajo | D-03, D-08 a D-13 | Alta | Pensado para programar por iteraciones, no para ingeniería de requisitos |

## 3. Lo que está bien resuelto y debe conservarse

1. **Principios de integridad**: inventario append-only, saldo derivado, operaciones que no se borran, snapshot en la venta, idempotencia. Son correctos y no dependen del giro; pertenecen al núcleo de los módulos generales.
2. **Local-first con API como frontera** y sincronización por eventos con propiedad del dato explícita.
3. **Distinción OEM / comercial** y compatibilidad solo por tabla de aplicaciones.
4. **Regla de descuentos** completa y fechada.
5. **Reglas fiscales** (un folio, una factura; factura global; nota de crédito).
6. **Disciplina de "no inventar"**: las fuentes marcan de forma consistente lo que está "por definir".
7. **Aceptación humana por fase** y separación de roles en el desarrollo.

## 4. Problemas de fondo

### 4.1 Tres definiciones de alcance superpuestas

Hay tres sistemas de fases que no coinciden y usan los mismos nombres:

| Fuente | Fase 1 | Fase 2 | Fase 3 |
|---|---|---|---|
| D-01 §14 | Núcleo local (incluye compras, clientes, proveedores) | Backoffice ampliado (compatibilidad, cotizaciones, crédito, fiscal) | Portal Laravel |
| D-02 | Olas P0–P2 = MVP | "Fase 2 taller" = ola P4 | — |
| D-03 §7 (propuesta comercial) | E0–E7: catálogo, POS, inventario, CFDI | Operación comercial: traspasos, disponibilidad en red, cotización, catálogo público | Central y sincronización |
| D-15 | Descubrimiento | Requisitos | Arquitectura |

"Fase 2" significa cuatro cosas distintas. En la propuesta comercial, tal como la resume D-03, **el taller no aparece en ninguna de las tres fases**, aunque D-02 lo llama "central para el cliente".

### 4.2 El núcleo no existe como concepto

Todas las fuentes anteriores a D-15 tratan el sistema como un producto de refaccionarias. Las reglas del giro están en el primer nivel (la regla 1 de `CLAUDE.md` es la compatibilidad vehicular). No hay gestión de módulos más allá de una lista de interruptores (D-01 §6.5), ni licenciamiento, ni servicio de notificaciones, ni gestión documental, ni catálogos generales separados de los automotrices.

### 4.3 El taller está repartido y sin dueño

Las funciones de taller están en M-19 a M-21 (posteriores) y además incrustadas en cinco módulos del MVP. Ninguna fuente dice en qué momento exacto sale la refacción del inventario ni cuándo nace el documento que se cobra (C-22). Es justo el riesgo que D-15 pide evitar.

### 4.4 Dependencias circulares de despliegue

La fundación (ola P0) exige dar de alta dispositivos "en el portal central", que es de la ola P5. El modo emergencia exige una base central con detalle completo y sincronización fresca, que es de la misma ola P5.

### 4.5 Calendario

D-03 se apoya en un sprint de 14 días (26 nov – 9 dic) para la Fase 1 comercial. Al 29 de noviembre no hay plan maestro, ni estado, ni código. El proceso de cinco fases de D-15 exige aprobar requisitos, arquitectura, historias y especificaciones antes de programar. Ambos calendarios no pueden cumplirse a la vez (R-01).

## 5. Sobre el cliente de validación

Las fuentes dan pocas pistas, pero relevantes, sobre Juquilita:

- Razón comercial: "Muelles y Tracto-Refacciones Juquilita" (D-13). Vende muelles y refacciones para tractocamión.
- Catálogo inicial: 389 productos de dos marcas de muelles (KATAI y ENSA), sin precios (D-06 §6).
- Tiene hoy 1 sucursal (D-02 §12.1), aunque D-01 planea 5.
- El catálogo de servicios de taller que se cita es de muelles: cambio de hoja, refuerzo, arqueo, bujes y abrazaderas (D-02 §5.1).
- La orden de servicio admite "vehículo, maquinaria o equipo" y "horas de uso".

Consecuencia para el análisis: el primer escenario real no es una refaccionaria de autos ligeros con taller mecánico general, sino un negocio de **suspensión y vehículo pesado**. La taxonomía marca-modelo-año-motor, la búsqueda por placa y el flujo típico de taller automotriz deben validarse contra esa realidad antes de fijar requisitos (DP-08).

## 6. Conclusión

La base funcional de la refaccionaria es sólida y reutilizable. Para convertirla en la plataforma que pide D-15 hacen falta, en este orden: (1) resolver el encaje con el compromiso comercial vigente, (2) definir el núcleo y la frontera con las extensiones de giro, (3) diseñar el taller como subsistema, (4) definir el CRM desde cero, y (5) recuperar las funcionalidades de D-01 que D-02 dejó sin módulo.
