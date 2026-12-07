# Roadmap

Fase 4 — 2026-11-29 — Estado: PROPUESTO en su redacción; la Fase 4 se aprobó como línea base (DEC-056).

> **Aviso de la auditoría del 2026-12-07:** el roadmap fija el orden por dependencias y no se actualiza con el avance. Fechas y alcance vigentes: `docs/plan-19-dic/` (DEC-237 y siguientes); avance por módulo: `docs/estado-por-modulo.md`.

## 1. Lo que este roadmap es y no es

Ordena el trabajo por **dependencia** y da **tamaños relativos**. No da fechas: no existe todavía una velocidad medida del equipo, el calendario original ya no es alcanzable (C-32) y las fechas son un acuerdo entre el dueño del producto y el cliente de validación (DP-01). Cuando se mida la velocidad de las dos primeras iteraciones, los puntos de cada etapa se convierten en un rango de fechas.

## 2. Estrategia en dos dimensiones [D-15 §8]

```mermaid
flowchart LR
    subgraph T [Capacidades transversales]
        T1[E1: organización, seguridad, autorizaciones, bitácora, folios, parámetros, terminales, identidad global, bandeja de salida, respaldo]
        T2[E2: archivos con cámara, firmas, avisos]
        T3[V1: sincronización, consola central, licencias, configuración por versiones]
    end
    subgraph V [Escenario vertical: refaccionaria con taller]
        V1[E1: catálogo y compatibilidad, inventario, compra directa, venta, caja, crédito, CFDI]
        V2[E2: órdenes de servicio de extremo a extremo]
        V3[V1: varias sucursales, compras y finanzas completas, CRM comercial, taller avanzado]
    end
    T1 --> V1
    V1 --> T2
    T2 --> V2
    V2 --> T3
    T3 --> V3
```

Recomendación sobre los dos flujos del MVP: **dividirlos en dos entregas con un solo diseño** (DEC-036). El taller depende de clientes, catálogo, inventario, ventas y caja; no puede validarse antes que ellos. Lo que el taller necesita del resto ya está en el modelo desde E1: servicios en el catálogo, reservas por documento, líneas surtidas por origen y referencia de origen en el documento de venta.

## 3. Etapas

### Etapa 0 — Aprobaciones (sin construcción)

| Actividad | Responsable | Desbloquea |
|---|---|---|
| Aprobar o corregir los supuestos DEC-035 a DEC-055 — **hecho el 2026-11-30 (DEC-058)** | Dueño del producto | Todo |
| Acordar con el cliente de validación el alcance y el calendario de E1 | Dueño del producto | Etapa 1 |
| Aportar los documentos faltantes o declararlos sin vigencia | Dueño del producto | Verificación de reglas RN |
| Elegir PAC | Dueño del producto y contador | EP-FIS-01 |
| Datos reales del cliente (DP-08) y sus diez respuestas sobre el taller | Cliente de validación | Semillas, FR-POS-012, E2 |
| Aceptar los ADR — **hecho el 2026-11-30 (DEC-059)** — y el modelo de datos — aprobado como línea base con la Fase 3 (DEC-056) | Dueño del producto y responsable técnico | Primera migración |
| Aprobar las especificaciones de la Etapa 1 — **hecho el 2026-11-30 (DEC-060)** | Dueño del producto | Construcción |

### Etapa 1 — Cimientos (E1, parte A) — 75 puntos

EP-CORE-01, EP-CORE-02, EP-CORE-03 (sin avisos), EP-SYN-01, y la estructura del proyecto: anfitrión, pruebas de arquitectura, canal de peticiones, integración continua, instalación repetible.

Resultado verificable: un usuario inicia sesión desde una terminal enrolada, con permisos por sucursal, y toda acción queda en bitácora.

### Etapa 2 — Maestros (E1, parte B) — 75 puntos

EP-TER-01, EP-CAT-01, EP-CAT-02, EP-AUT-01. En paralelo, el cliente carga su catálogo y precios con las importaciones.

Resultado verificable: el vendedor encuentra una parte por número o por vehículo y ve su precio según el cliente.

### Etapa 3 — Inventario y compras (E1, parte C) — 69 puntos

EP-INV-01, EP-INV-02, EP-COM-01.

Resultado verificable: existencias de apertura cargadas; una compra recibida aumenta la existencia y recalcula el costo; el saldo coincide con los movimientos.

### Etapa 4 — Venta, caja y crédito (E1, parte D) — 79 puntos

EP-VEN-01, EP-VEN-02, EP-VEN-03, EP-POS-01, EP-FIN-01.

Resultado verificable: el flujo comercial de D-15 §8 completo, de la búsqueda al corte de caja.

### Etapa 5 — Fiscal, seguimiento y reportes (E1, parte E) — 52 puntos

EP-FIS-01, EP-CRM-01, EP-REP-01. Lo fiscal puede correr en paralelo desde la Etapa 4 si el PAC está elegido.

Resultado verificable: criterio de salida de las fuentes — dos semanas vendiendo, facturando y cuadrando inventario solo con el sistema [D-02 §10]. **Aceptación de E1.**

### Etapa 6 — Taller (E2) — 186 puntos

Orden interno: (a) lo general que el taller necesita: anticipos, documentos de otro origen, conceptos comerciales, unidades (la bandeja de avisos pasó a V1, DEC-209); (b) EP-TAL-01; (c) EP-TAL-02; (d) EP-TAL-03; (e) EP-TAL-04; (f) EP-TAL-05 y lo complementario.

Resultado verificable: los dieciocho pasos de D-15 §8 en una orden real, con inventario y cobro sin duplicados. **Aceptación de E2.**

Las especificaciones del taller se aprueban durante las Etapas 3 a 5, con las respuestas del negocio.

### Etapa 7 — Primera versión comercial (V1) — 213 puntos

Sincronización y consola; compras y finanzas completas; taller avanzado; CRM comercial; consolidado; bandeja de avisos, tareas automáticas de CRM por eventos del taller y recordatorio de próximo servicio (DEC-209). Requisito previo: definir el modelo de licenciamiento (DP-27) y el hospedaje central.

### Etapa 8 — Segunda versión (V2) — 42 puntos

Precios por sucursal, flotillas, lotes y series, operación sin servidor de sucursal.

## 4. Dependencias entre etapas

```mermaid
flowchart LR
    E0[0 Aprobaciones] --> E1[1 Cimientos]
    E1 --> E2[2 Maestros]
    E2 --> E3[3 Inventario y compras]
    E3 --> E4[4 Venta, caja, crédito]
    E4 --> E5[5 Fiscal, seguimiento, reportes]
    E5 --> A1{{Aceptación E1}}
    E4 --> E6[6 Taller]
    A1 --> E6
    E6 --> A2{{Aceptación E2}}
    A2 --> E7[7 Primera versión comercial]
    E7 --> E8[8 Segunda versión]
```

La Etapa 6 puede iniciar su parte (a) al terminar la Etapa 4, mientras E1 está en validación con el cliente.

## 5. Tamaños

| Tramo | Historias | Puntos | Proporción del total hasta V2 |
|---|---|---|---|
| E1 | 75 | 350 | 44 % |
| E2 | 40 | 186 | 24 % |
| V1 | 36 | 213 | 27 % |
| V2 | 6 | 42 | 5 % |
| **Total** | **157** | **791** | |

Los puntos de V1 y V2 son menos confiables: sus historias no están detalladas.

## 6. Relación con el compromiso comercial vigente

La propuesta al cliente de validación, según la resume D-03 §7, tiene tres fases: (1) catálogo, punto de venta, inventario y CFDI; (2) operación comercial; (3) central y sincronización. El taller no aparece en ninguna.

| Fase comercial (D-03) | Corresponde a |
|---|---|
| Fase 1 | Etapas 1 a 5, salvo crédito, cotización y CRM, que la propuesta ubicaba después |
| Fase 2 | Parte de V1 (traspasos, existencia en red) y cotización |
| Fase 3 | Sincronización y consola de V1 |
| Sin fase | Taller (Etapa 6) |

Esto debe conciliarse con el cliente antes de iniciar (DP-01): o el taller se agrega al contrato, o se desarrolla como inversión de producto. El expediente no puede decidirlo.

## 7. Riesgos del roadmap

| Riesgo | Señal temprana | Respuesta |
|---|---|---|
| El catálogo del cliente no está listo (R-33 y D-02 §14.8) | Al terminar la Etapa 2 no hay precios cargados | La Etapa 4 se prueba con datos de demostración; la aceptación de E1 se retrasa, no la construcción |
| PAC sin elegir | Inicio de la Etapa 4 sin PAC | Aceptar E1 en dos partes |
| Las respuestas sobre el taller no llegan | Etapa 4 sin respuestas | La Etapa 6 inicia por su parte (a) y por recepción, que dependen menos de ellas |
| La plataforma retrasa a la refaccionaria (R-02) | La Etapa 1 supera su tamaño | El núcleo se limita a lo listado en E1; nada de V1 entra antes |
