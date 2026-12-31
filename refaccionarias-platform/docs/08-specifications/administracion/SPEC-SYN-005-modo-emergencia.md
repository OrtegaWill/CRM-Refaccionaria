# SPEC-SYN-005 — Modo emergencia: vender contra el central cuando cae el servidor de la sucursal

| | |
|---|---|
| Módulo | SYN (orquesta); VEN, POS, INV y CORE aportan sus contratos en modo central y en la conciliación |
| Entrega | V2 (después de V1-a operando) |
| Estado | **Aprobada (DEC-243)** el 2026-12-06 por el dueño del producto, con DV2-01 = A y DV2-06 = B, y las demás dudas DV2-02 a DV2-09 resueltas por su recomendación escrita (§12). Lo marcado «pendiente de dato» lo fija el negocio y no se inventa. Aplicada por SC-035 |
| Depende de | ADR-015 (Aceptado, DEC-243); SPEC-SYN-001, SPEC-SYN-002, SPEC-SYN-003; SPEC-VEN-001; SPEC-POS-001; SPEC-INV-001; SPEC-CORE-001, 002 |
| Decisiones | DEC-085, DEC-086, DEC-093, DEC-140, DEC-243; ADR-012, ADR-015, ADR-016; DV2-01 a DV2-09 (§12) |

## 1. Objetivo

Que la sucursal siga cobrando ventas de contado cuando su servidor no responde y hay internet, sin dos fuentes de verdad, y que todo quede en la sucursal al volver, sin duplicar.

## 2. Alcance

Incluye: activar y cerrar la emergencia; suspender la venta en la sucursal; sesión de PC y usuario contra el central; turno de emergencia; venta de contado con folio de la serie de emergencia; consulta de precio y última existencia; conciliación; tablero de estado en el portal.

No incluye: nivel 2, la terminal sin red (DV2-01); crédito, devoluciones, cancelaciones y factura en emergencia (ADR-015 punto 4); caída del central; taller.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-014 (pasa de FUT a V2 con ADR-015; el cambio en el requisito va por SC del coordinador); FR-SYN-013 solo como referencia; NFR-OFF-02 |
| Reglas | BR-SYN-004, 005; BR-CORE-003, 004, 006; BR-INV-001, 006; BR-VEN-004, 007, 008; BR-FIS-001, 002 |
| Historias | US-SYN-020 (reformulada), US-SYN-021 a 023 (Anexo A) |
| Criterios | AC-V2-30 a 37 (Anexo A) |

## 4. Entidades y modelo de datos

Nuevas, nombres provisionales:

| Tabla | Vive en | Columnas (además de id, empresa, sucursal, creado_por, creado_en, version) |
|---|---|---|
| `syn_emergencia` | Central | `estado` (`emergencia`, `conciliando`, `cerrada`), `epoca`, `abierta_por`, `abierta_en`, `motivo`, `ultimo_latido_visto`, `cerrada_por`, `cerrada_en`, `resultado_verificacion` |
| `syn_emergencia_paso` | Central | `emergencia_id`, `paso` (1 a 5, ADR-015 punto 9), `estado`, `inicio`, `fin`, `detalle` |
| `syn_emergencia_local` | Sucursal | `emergencia_id`, `estado` (`ventaSuspendida`, `aplicando`, `aplicada`), `aplicado_hasta`; una fila activa a la vez |
| `core_serie_folio` (existe) | Ambos | Se agrega la marca `emergencia` y su prefijo propio por tipo de documento (DV2-05 = A; el prefijo, **pendiente de dato**) |
| `core_credencial_central` (nombre provisional) | Central | Credencial de emergencia propia (DV2-06 = B), dada de alta antes: usuario, resumen de la credencial, estado. El factor de posesión es la PC autorizada (ADR-016) |

Documentos de VEN y POS y movimientos de INV: se agregan `epoca` y `modo` (`normal`, `emergencia`) donde no existan. Ventas de emergencia en INV: `inv_movimiento` con marca `emergencia` y referencia al documento (BR-INV-003).

## 5. Contratos

Rutas del central (`/api/v1/syn/emergencia`), convenciones de `catalogo-api.md` §1; la sucursal y la empresa salen de la sesión, salvo en el portal, donde la sucursal es el recurso administrado y se valida contra los permisos del usuario.

| Operación | Ruta | Permiso |
|---|---|---|
| Estado de las sucursales | `GET /syn/emergencia` | `syn.estado.consultar` |
| Abrir | `POST /syn/emergencia` `{ sucursalId, motivo }` + segundo factor | `syn.emergencia.activar` |
| Pedir cierre y conciliar | `POST /syn/emergencia/{id}/cerrar` `{ motivo? }` | `syn.emergencia.activar` |
| Avance | `GET /syn/emergencia/{id}` | `syn.estado.consultar` |
| Sesión de PC en emergencia | `POST /syn/emergencia/sesion` (con huella, sin desafío) y `POST /syn/emergencia/sesion/desafio` + `/sesion` (solo método anterior) | Sin sesión; PC reconocida por huella de proxy de confianza o por prueba de posesión (ADR-016), y credencial central |
| Venta, cobro y turno en emergencia | Las mismas rutas de VEN y POS servidas por el central en modo emergencia | Las de siempre, más `syn.emergencia.operar` |

Errores: 409 `syn.emergencia.activa` (la sucursal intenta confirmar con emergencia abierta); 409 `syn.emergencia.sucursal_en_linea` (latido reciente); 422 `syn.emergencia.operacion_no_permitida` (crédito, devolución, factura…); 422 `syn.emergencia.sin_existencia` (parámetro apagado); 409 `syn.emergencia.verificacion_con_diferencias`.

Eventos (sucursal ← central): `ven.documento.confirmado`, `pos.pago.registrado`, `pos.turno.abierto`, `pos.turno.cerrado`, todos con `modo: "emergencia"` y `epoca`. Orden nueva del central: `suspenderVenta` (lista cerrada de SPEC-SYN-002 §10).

## 6. Flujos

1. **Abrir:** gerente de la sucursal en el portal (DV2-09 = A) → central comprueba falta de latido durante `syn.emergencia.minutos_sin_latido` (**pendiente de dato**, DV2-04; sin valor capturado no se puede abrir) → crea `syn_emergencia`, época y orden `suspenderVenta` → bitácora. Misma transacción.
2. **Operar:** la PC abre la aplicación desde caché → detecta servidor caído (NFR-OFF-02) → ofrece «entrar en emergencia» si el central dice `emergencia` → se reconoce la PC (huella del proxy de confianza, o firma de desafío en el método anterior) → usuario con credencial central → abre turno de emergencia → vende de contado (DV2-03 = A: solo contado, cobro, turno y consultas).
3. **Venta:** igual a SPEC-VEN-001 y SPEC-POS-001 en una transacción del central (BR-VEN-008), con folio de la serie de emergencia, sin reserva ni salida de inventario; cada línea guarda copia de lo vendido (BR-VEN-007) y, si aplica, la marca `sinExistenciaConocida` (solo con `inv.emergencia.vender_sin_existencia` encendido en la sucursal; apagado por omisión, DV2-07 = B). La factura se pide después en la sucursal, en el plazo que fije el negocio (DV2-08, **pendiente de dato**) o va a la global.
4. **Volver:** la sucursal llama, recibe 409 o la orden y suspende la venta. Cierre y conciliación según ADR-015 punto 9; al cerrar, el central emite la orden `reanudarVenta`, que levanta la suspensión de esa emergencia (DEC-278).

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Solo una emergencia abierta por sucursal | ADR-015 punto 1 | 409 |
| PC activa reconocida: por huella (equipo ADR-018) o por clave pública replicada (método anterior); la huella de 32 bytes viaja en `syn.pc.actualizada` (sin certificado ni llave, DEC-276) | ADR-016, ADR-018 | 403 `syn.pc.no_autorizada` |
| La huella solo se acepta del proxy de confianza del central (dirección exacta de Caddy); un encabezado de huella que llegue por otra vía se ignora. No se cae al método anterior; sin huella válida, la petición se rechaza | ADR-018 decisión 12 | 403 `syn.emergencia.equipo_no_autorizado` |
| En **cada** petición de emergencia, la huella del encabezado coincide con la de la PC del token y esa PC sigue `Activa` | ADR-018 decisión 5 | 403 `syn.emergencia.equipo_no_autorizado` |
| Huella desconocida para el central, de otra sucursal, o de PC suspendida o revocada | ADR-018 decisión 5, ADR-016 punto 3 | 403 `syn.emergencia.equipo_no_autorizado` (un solo código; la respuesta no distingue el caso, para no servir de oráculo para enumerar equipos; el motivo exacto solo en bitácora) |
| Usuario con `syn.emergencia.operar` en esa sucursal | BR-CORE-003 | 403 |
| Venta solo de contado | ADR-015 punto 4 | 422 |
| Sin existencia conocida suficiente y parámetro apagado | BR-INV-006 | 422 |
| Precio y descuento con la última versión publicada | BR-CAT-002, BR-VEN-004 | Normal |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Petición repetida | Idempotencia de siempre (ADR-011): mismo folio |
| Sucursal arranca desde respaldo durante la emergencia | Primero época (SPEC-SYN-002 §8.9), luego paso 3 |
| Conciliación interrumpida | Se reanuda en el paso registrado; cada aplicador es idempotente por identificador global |
| Diferencia en verificación | No se abre la venta; cola de revisión; decide una persona |
| La sucursal estaba viva y otras PCs vendían | La orden `suspenderVenta` las detiene en la siguiente llamada; lo vendido localmente sube en el paso 2 sin choque de folios (series distintas). Existencia posiblemente negativa: lista de negativos |
| Se pierde internet durante la emergencia | La PC no puede operar; papel |

## 9. Seguridad

- Acceso remoto con segundo factor para abrir y cerrar (DEC-086); el usuario entra con su credencial de emergencia propia más la PC autorizada (DV2-06 = B).
- La contraseña de mostrador no sube; certificados fiscales no suben.
- CORS solo para los orígenes registrados de cada sucursal.
- Bitácora en el central de apertura, cierre, cada sesión y cada venta; viaja a la sucursal en la conciliación.
- Permisos nuevos: `syn.emergencia.activar` (Gerente de sucursal, alcance de su sucursal; DV2-09 = A) y `syn.emergencia.operar` (cajeros que se den de alta para emergencia, alcance sucursal). Se agregan a `permisos.md` por SC del coordinador al planear la ola.

## 10. Pruebas

| Nivel | Casos mínimos |
|---|---|
| Integración | Abrir con latido reciente (rechazo); venta y cobro de emergencia; operación prohibida; conciliación completa; conciliación repetida (cero duplicados); verificación con diferencia |
| Concurrencia | Sucursal que vuelve mientras se vende en emergencia; dos cierres simultáneos |
| Seguridad | PC revocada; usuario sin permiso; origen no registrado |
| Extremo a extremo | Servidor apagado → venta en emergencia → servidor encendido → conciliación → kardex y corte cuadran |
| Mutaciones | Folio de emergencia, aplicación de salidas, verificación de totales (DEC-110) |

## 11. Plan técnico (orden propuesto)

1. Trabajador de servicio en la aplicación (pantallas; sin datos de negocio). 2. Estado de emergencia y orden `suspenderVenta` (SYN central y sucursal). 3. Sesión de emergencia (CORE y SYN central). 4. Serie de emergencia (CORE). 5. Venta, cobro y turno en modo central (VEN, POS). 6. Aplicadores de conciliación en la sucursal (VEN, POS, INV). 7. Verificación y portal (SYN-003). Todo complejo (DEC-104).

## 12. Preguntas abiertas

Negocio (DEC-243): DV2-01 = A (solo servidor caído con internet; nivel 2 fuera); DV2-02 = A (V2, tras V1-a operando); DV2-03 = A (solo contado, cobro, turno y consultas); DV2-05 = A (serie propia con prefijo distinto); DV2-06 = B (credencial de emergencia propia más la PC); DV2-07 = B (vender sin existencia conocida con parámetro, apagado por omisión); DV2-09 = A (abre y cierra el gerente, con segundo factor y bitácora).

**Resuelto por DEC-302 (2026-12-23, Ortega):** DV2-04 = 3 minutos sin latido antes de permitir abrir (`syn.emergencia.minutos_sin_latido`; es el mínimo de silencio que el central comprueba antes de permitir que el gerente abra la emergencia, DV2-09 = A; no abre sola); DV2-05 = prefijo `EMG-{CODIGO_SUCURSAL}-` y consecutivo independiente de seis dígitos por sucursal, persistente y sin reinicio. Sigue pendiente DV2-08 (plazo para pedir factura de una venta de emergencia).

**Pendiente de dato (sin valor inventado):** DV2-04 minutos sin latido antes de permitir abrir (sin valor, no se habilita); prefijo de la serie de emergencia (DV2-05); DV2-08 plazo para pedir factura de una venta de emergencia (recomendación: el mismo de una venta normal; lo confirman el negocio y el contador).

Técnicas (decide el coordinador en el plan técnico de cada iteración; no bloquean la especificación):
- **T-01.** No hay trabajador de servicio hoy. Recomendación: agregarlo solo para los archivos de la aplicación (cumple ADR-012).
- **T-02.** Identidad de la PC: aplicación en el origen de la sucursal con CORS (recomendada) o página del central con segunda activación de cada PC.
- **T-03.** Tiempo de vida de la orden `suspenderVenta` y qué ve el cajero de la sucursal mientras tanto.
- **T-04.** Columnas `epoca` y `modo` en documentos ya construidos: migración aditiva sin datos.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto (Ortega) | 2026-12-06 | Aprobada, DEC-243 punto 9 (recomendaciones escritas de `dudas-negocio.md`; aplicada por SC-035) |

## Anexo A. Historias y criterios de aceptación

Traídos de `docs/propuestas/v2/SPEC-V2-borrador-historias.md` (SC-035). Las historias con sufijo o número nuevo se agregan a `07-backlog/historias-usuario.md` por solicitud de cambio del coordinador. Todas **complejas** (DEC-104). Los números de los criterios son **de ejemplo**, no datos del negocio; cada uno se comprueba con una prueba que pasa o falla (L4).

| Id | Historia | FR / BR | Criterios | Depende de | Pts |
|---|---|---|---|---|---|
| US-SYN-020 (reformulada) | Como cajero quiero seguir cobrando de contado contra el central si cae el servidor de la sucursal | FR-SYN-014; ADR-015 | AC-V2-30 a 33 | V1-a operando | 8 |
| US-SYN-021 (prop.) | Como gerente quiero abrir y cerrar la emergencia de mi sucursal desde el portal con segundo factor | ADR-015 puntos 1, 2; DEC-086 | AC-V2-34, 35 | US-SYN-020 | 3 (est.) |
| US-SYN-022 (prop.) | Como administrador quiero que al volver el servidor todo lo vendido en emergencia quede en la sucursal sin duplicar | ADR-015 punto 9; BR-SYN-004 | AC-V2-36, 37 | US-SYN-020 | 5 (est.) |
| US-SYN-023 (prop.) | Como cajero quiero que la aplicación abra aunque el servidor de la sucursal no responda | ADR-015 consecuencias; NFR-OFF-02 | AC-V2-30 | — | 2 (est.) |

```gherkin
# AC-V2-30 — US-SYN-020, US-SYN-023
Dada la sucursal S1 en emergencia y una PC activa de S1
Cuando el servidor de S1 está apagado y se abre la aplicación
Entonces la aplicación abre y ofrece entrar en emergencia

# AC-V2-31 — ADR-015 punto 5
Cuando el cajero cobra una venta de contado de 250.00
Entonces el folio es de la serie de emergencia de S1 y el siguiente es consecutivo

# AC-V2-32 — ADR-015 punto 4
Cuando el cajero intenta una venta a crédito o una devolución
Entonces responde 422 syn.emergencia.operacion_no_permitida

# AC-V2-33 — BR-INV-006
Dado el parámetro de venta sin existencia en emergencia apagado y última existencia conocida de A en 0
Cuando se vende A
Entonces responde 422 syn.emergencia.sin_existencia

# AC-V2-34 — ADR-015 punto 2
Dado que S1 llamó al central hace menos del tiempo configurado
Cuando el gerente abre la emergencia
Entonces responde 409 syn.emergencia.sucursal_en_linea

# AC-V2-35 — ADR-015 punto 1
Dada S1 en emergencia
Cuando su servidor vuelve e intenta confirmar una venta
Entonces responde 409 syn.emergencia.activa

# AC-V2-36 — ADR-015 punto 9
Dadas 12 ventas de emergencia por 3,000.00
Cuando se cierra y concilia
Entonces S1 tiene esas 12 ventas con sus folios, sus pagos, su turno y 12 grupos de salidas con marca emergencia
Y la verificación de totales no tiene diferencias y S1 reabre la venta

# AC-V2-37 — BR-SYN-004
Cuando la conciliación se repite completa
Entonces no hay ventas, pagos ni movimientos duplicados
```

**Resuelto por DEC-307 (DV2-08):** el plazo para pedir factura de una venta de emergencia es el mismo que el de una venta normal.
