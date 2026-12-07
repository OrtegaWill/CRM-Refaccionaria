# Hoja de dudas de negocio — V2 y ADR-015 (BORRADOR)

**Resueltas por DEC-243 y aplicadas en SC-035** (resultado al final de cada fila). Texto original: Para Ortega. Ninguna está decidida: los borradores siguen la recomendación y la citan (DV2-nn). Los valores
(minutos, porcentajes, plazos) los da el negocio; aquí no se inventa ninguno. No se aprueban por delegación
(DEC-237 punto 3).

**(diseño)** cambia tablas o contratos: se contesta antes de aprobar la especificación. **(dato)** solo fija
configuración y puede llegar después.

## A. Modo emergencia (ADR-015)

| Id | Duda | Opciones | Recomendación | Fuente |
|---|---|---|---|---|
| DV2-01 (diseño) | ¿Qué falla se cubre? | A) Solo servidor caído con internet (emergencia contra el central). B) También la terminal sin red ni internet (nivel 2, vende sola). C) Ambas | **A.** Es lo que pidió DEC-093; B duplica reglas en el navegador (`arquitectura-local-first.md` §4) y la caída total sigue con papel | DEC-093; FR-SYN-013; ADR-012 · **SC-035 (DEC-243): A (Ortega)** |
| DV2-02 (diseño) | ¿En qué entrega? | A) V2, tras V1-a operando. B) Junto con V1-a | **A.** Requiere sincronización probada (SC-009 §2, DP-05) | SC-009; plan 19-dic §2 · **SC-035 (DEC-243): A** |
| DV2-03 (diseño) | ¿Qué se puede hacer en emergencia? | A) Solo venta de contado, cobro, turno y consultas. B) Además crédito con saldo consolidado del central. C) Además devoluciones | **A.** El saldo del central puede estar atrasado; devolver exige el documento original, que puede no estar en el central | ADR-015 punto 4; `arquitectura-local-first.md` §6 · **SC-035 (DEC-243): A** |
| DV2-04 (dato) | ¿Cuántos minutos sin noticias de la sucursal antes de permitir abrir la emergencia? | Valor del negocio | Sin valor por omisión: no se habilita hasta capturarlo | ADR-015 punto 2 · **SC-035 (DEC-243): pendiente de dato** |
| DV2-05 (diseño + dato) | Folios de emergencia | A) Serie propia por sucursal y tipo, con prefijo distinto. B) Misma serie, reservando un bloque | **A.** No choca nunca y se distingue en el ticket. El prefijo lo elige el negocio | BR-CORE-006; SPEC-SYN-002 §9.4 · **SC-035 (DEC-243): A; prefijo pendiente de dato** |
| DV2-06 (diseño) | ¿Con qué credencial entra el cajero en emergencia? | A) La del portal central (con segundo factor). B) Una credencial de emergencia propia, dada de alta antes. C) Solo entran gerentes | **B** para cajeros con permiso `syn.emergencia.operar`, más la PC autorizada como factor de posesión; decide si basta como «protección equivalente» de DEC-086 | DEC-085; DEC-086; SPEC-SYN-002 §10 · **SC-035 (DEC-243): B (Ortega)** |
| DV2-07 (diseño) | Sin existencia conocida, ¿se vende en emergencia? | A) No. B) Sí, con parámetro por sucursal y lista de negativos al conciliar | **B**, apagado por omisión (BR-INV-006) | BR-INV-006; FR-INV-014 · **SC-035 (DEC-243): B** |
| DV2-08 (dato) | ¿Hasta cuándo puede el cliente pedir factura de una venta de emergencia? | Valor del negocio y del contador | Mismo plazo que una venta normal; si no se pide, factura global | BR-FIS-001; SPEC-FIS-001 · **SC-035 (DEC-243): pendiente de dato** |
| DV2-09 (diseño) | ¿Quién abre y cierra la emergencia? | A) Gerente de la sucursal. B) Solo administración central | **A**, con segundo factor y bitácora | ADR-015 punto 2 · **SC-035 (DEC-243): A** |

## B. Precios por sucursal

| Id | Duda | Opciones | Recomendación | Fuente |
|---|---|---|---|---|
| DV2-10 (diseño) | ¿Quién pone el precio de sucursal? | A) El gerente de la sucursal (dato de la sucursal). B) Solo la oficina central, por sucursal | **A**, dentro de la política que fija la empresa. Si B, cambia el dueño del dato y las rutas aceptarían sucursal | US-CAT-011; SPEC-SYN-002 §5; BR-CAT-003 · **SC-035 (DEC-243): A** |
| DV2-11 (diseño) | ¿Cómo es «la política de la empresa»? | A) Rango en % sobre el precio de empresa, por lista. B) Igual, además por categoría. C) Lista de conceptos permitidos | **B** (la categoría es opcional). Los porcentajes los da el negocio (DP-26) | RN-26; DP-26 · **SC-035 (DEC-243): B; porcentajes pendiente de dato** |
| DV2-12 (diseño) | Si la política cambia y un precio queda fuera | A) Deja de aplicarse y se lista. B) Se cierra solo. C) Sigue hasta que alguien lo cambie | **A.** No se edita ni se borra nada | BR-CAT-003; BR-CORE-005 · **SC-035 (DEC-243): A** |
| DV2-13 (dato) | ¿Hay listas sin precio de sucursal? | Valor del negocio | Sin política, no hay precio de sucursal | DP-26 · **SC-035 (DEC-243): pendiente de dato** |

## C. Flotillas

| Id | Duda | Opciones | Recomendación | Fuente |
|---|---|---|---|---|
| DV2-14 (diseño) | BR-VEN-014 es de clase A (giro). ¿Se reclasifica como general (unidad del cliente)? | A) Sí, G. B) Queda en AUT | **A.** La unidad ya es genérica en TER (ADR-008); así VEN no conoce el giro | ADR-008; regla dura 2 · **SC-035 (DEC-243): A** |
| DV2-15 (diseño) | ¿Límite de crédito por unidad o por cliente? | A) Por cliente. B) Por cliente y por unidad | **A**, como BR-VEN-014 | BR-VEN-014; SPEC-FIN-001 · **SC-035 (DEC-243): A** |
| DV2-16 (diseño) | ¿Lista de personas autorizadas a comprar por el cliente? | A) No; se guarda el nombre de quien recoge. B) Lista obligatoria | **A** en V2; B como cambio después | SPEC-TAL-002 N4 · **SC-035 (DEC-243): A** |
| DV2-17 (diseño) | Unidad por documento o por línea | A) Por documento. B) Por línea | **A.** Una venta por unidad es lo común; B complica facturación | FR-VEN-017 · **SC-035 (DEC-243): A** |
| DV2-18 (diseño + contador) | ¿La factura consolidada detalla la unidad de cada consumo? | A) No. B) Sí, en la descripción. C) Lo que diga el contador | **C.** No se inventan campos fiscales; depende del proveedor de timbrado (sin elegir) | FR-FIS-012; DP-15 · **SC-035 (DEC-243): C; pendiente de dato (contador)** |

## D. Lotes y series

| Id | Duda | Opciones | Recomendación | Fuente |
|---|---|---|---|---|
| DV2-19 (diseño) | ¿Se construye? FR-INV-018 está PROPUESTO y sin evidencia de necesidad en el cliente de validación | A) Sí en V2. B) Posponer hasta que un cliente lo pida | **B**, salvo que Ortega confirme productos con serie o lote; ahorra 8 puntos | FR-INV-018 · **SC-035 (DEC-243): B (Ortega): se pospone** |
| DV2-20 (diseño) | ¿Quién elige el lote al vender? | A) El vendedor lo captura. B) El sistema propone el más antiguo. C) Sin lote en la venta, solo en entradas | **A** para series; **B** para lotes | FR-INV-018 · **SC-035 (DEC-243): sin efecto (DV2-19 = B)** |
| DV2-21 (diseño) | ¿Caducidad y alertas? | A) No. B) Fecha opcional sin alertas. C) Con alertas | **B** | — · **SC-035 (DEC-243): sin efecto (DV2-19 = B)** |
| DV2-22 (diseño) | Serie única por producto o por empresa completa | A) Por empresa y producto. B) Por empresa | **A** | — · **SC-035 (DEC-243): sin efecto (DV2-19 = B)** |
| DV2-23 (diseño) | Producto con existencia que pasa a controlado | A) No se permite. B) Se carga un lote «sin identificar» | **A** (RP-INV-L3); B si hay que activarlo con mercancía en almacén | BR-INV-002 · **SC-035 (DEC-243): sin efecto (DV2-19 = B)** |

## Texto para aceptar (si se aceptan todas las recomendaciones)

> Acepto como borrador para programar después de V1-a: ADR-015 propuesto y las especificaciones de V2 de
> `docs/propuestas/v2/`, con las recomendaciones DV2-01 a DV2-23. Valores pendientes: DV2-04 (minutos),
> DV2-05 (prefijo), DV2-08 (plazo de factura), DV2-11 y DV2-13 (porcentajes y listas), DV2-18 (contador).
