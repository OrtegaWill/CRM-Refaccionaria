# IT-nnn (V1D-IN3) — Traspaso a otra sucursal: crear, autorizar, enviar y llegada al destino (borrador)

- Estado: **Borrador.** Se lanza con IN2 integrada y D-T06 y D-T07 decididas (`dudas.md`).
- Programador: uno, carril I (INV servidor). Modelo: **Opus** (inventario, costo y sincronización; DEC-177).
- Rama / worktree: `iter/IT-nnn-inv-traspaso-red` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (movimientos de inventario, costo, concurrencia, eventos). Integración .NET
  obligatoria, ≤ 10 min por corrida local. Segunda revisión con Opus (DEC-170: inventario y costo).

## Entrada
- Especificación: SPEC-INV-003 §5.1 (crear, autorizar, enviar, por recibir), §5.2 (`inv.traspaso.enviado`
  extendido), §6.2-6.4, §7 (RP-INV-01, 02, 04, 06, 07), §8, §9; SPEC-INV-002 §5.1 (estados y costo de
  envío, sin cambiarlo). Aprobada (DEC-239).
- Historias: US-INV-020 (parte: enviar). Criterios: parte de AC-INV-12 y AC-INV-13.
- Datos del negocio: límite de autorización por rol «pendiente de dato» (sin límite, todo traspaso pide
  autorización, como hoy). Sucursales y conceptos ficticios.

## Objetivo
El origen crea un traspaso a otra sucursal (directo o desde una solicitud recibida), lo autoriza sin
apartar, lo envía con su costo promedio; el destino lo ve en «por recibir» con su tránsito.

## Alcance
- **Sí:**
  1. `POST /api/v1/inv/traspasos` acepta `sucursalDestinoId` y `solicitudId?` (mutuamente excluyente con
     `almacenDestinoId`); desde una solicitud recibida copia sus líneas y marca la copia `atendida`
     (evento para que el destino la refleje).
  2. Autorizar y rechazar: los de SPEC-INV-002, **sin reserva** (RP-INV-01).
  3. Enviar: una `salida_traspaso` por línea con `costoEnvio` = costo promedio vigente del origen; RP-INV-04
     sin excepción de negativo; **no** suma tránsito local; publica `inv.traspaso.enviado` extendido en la
     misma transacción. Sin internet, envía igual (el evento queda en la bandeja).
  4. `AplicarTraspasoEntrante(sobre)` (D-T01) en el destino: crea `inv_traspaso_entrante` y sus líneas;
     tránsito derivado (D-T06); idempotente por id global del evento.
  5. `GET /inv/traspasos-entrantes?estado` (`.recibir`), con folio de origen; sin costos sin `cat.costo.consultar`.
  6. `inv.saldo.recalcular` respeta el tránsito derivado (D-T06).
  7. Bitácora de cada paso con `autorizacionId`.
- **No:** recibir (IN4); cierre con diferencia (IN5); la marca «por revisar» de DN-I-10 (D-T07); adaptador a
  SYN (IN6); pantallas.

## Reglas y criterios que aplica
BR-INV-001, 002, 004, 006, 007, 008; BR-CORE-003, 004; BR-SYN-004, 005; RP-INV-01, 02, 04, 06, 07.

## Archivos reservados
Crea: archivos nuevos `TraspasosRed*`, `TraspasosEntrantes*` en `Inventarios.Aplicacion` e `Inventarios.Api`;
`Pruebas/{Integracion,Unitarias}/Inventarios/TraspasosRed*`.
Modifica: `Modulos/Inventarios/**` (incluye `Traspasos.cs`, `RutasDeTraspasosYReposicion.cs`, `Libro.cs` o
donde viva el recálculo, `ErroresInventarios.cs`, `LEEME.md`); `catalogo-api.md` (filas de traspasos); esta
ficha. Usa sin modificar `EscenarioCentral.cs`. Si `inv/0006` no alcanza: migración nueva, número al
integrar, **avisar antes**. Mecánicos permitidos: contadores de rutas.

## Criterios comprobables (literales propios, L4)
1. En S1, C1 con existencia 10 y costo promedio 12.50; traspaso a S2 por 4 → autorizar no cambia
   `reservado` ni `existencia` de C1 (RP-INV-01).
2. Enviar → una `salida_traspaso` de 4 a 12.50; existencia de S1 = 6; `en_transito` de S1 sin cambio;
   un evento `inv.traspaso.enviado` con `sucursalDestinoId: S2` y línea `{ cantidadEnviada: 4, costoEnvio: 12.50 }`.
3. El arnés entrega el sobre a S2 → `GET /inv/traspasos-entrantes` lista el folio de S1 con 4 enviadas;
   tránsito de S2 para C1 = 4; disponible de S2 para C1 sin cambio (RP-INV-06).
4. Entregar el sobre dos veces → un solo entrante; tránsito sigue en 4.
5. `inv.saldo.recalcular` en S2 tras el criterio 3 → tránsito sigue en 4 (D-T06).
6. Enviar 11 con existencia 10 → 422 `inv.traspaso.cantidad_mayor_disponible`, aun con la excepción de
   negativo activa para ventas; ningún movimiento ni evento.
7. Carrera con barrera: envío del traspaso por 6 y venta de 6 sobre disponible 10 → una tiene éxito y la
   otra 422; nunca existencia negativa.
8. Dos envíos del mismo traspaso en carrera → uno 200 y otro 409 `inv.traspaso.transicion_invalida`; una
   sola salida por línea.
9. Desde una solicitud recibida de S2 → el traspaso lleva `solicitudId`; la copia queda `atendida`.
10. `sucursalDestinoId` = S1, de otra empresa o inactiva → 422 `inv.traspaso.sucursal_no_valida`;
    `sucursalDestinoId` y `almacenDestinoId` juntos → 422 `core.datos_invalidos`.
11. Cambiar el costo promedio de C1 en S1 después de enviar no cambia el `costoEnvio` guardado ni el del
    entrante (RP-INV-03).
12. Usuario de S3 → 404 en el traspaso de S1 y en el entrante de S2.
13. Traspaso entre almacenes de la misma sucursal: las pruebas existentes de SPEC-INV-002 en verde.
14. Build, formato, arquitectura e integración filtrada a `Integracion.Inventarios.` en verde, ≤ 10 min.

## Mutaciones que deben morir (DEC-110: inventario y concurrencia)
Enviar sin descontar el origen; reservar al autorizar; sumar el tránsito al disponible; usar el costo del
destino; duplicar el entrante con el evento repetido; aceptar la sucursal destino como alcance; quitar el
`FOR UPDATE` del envío.

## Riesgos
Toca `Traspasos.cs`, que usa el traspaso entre almacenes de E1: regresión posible; corre la batería de
INV completa en la CI. Si el recálculo de saldos vive fuera de la reserva, se detiene y avisa.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
