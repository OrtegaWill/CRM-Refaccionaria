# IT-nnn (V1D-IN1) — Contrato congelado de traspasos en red y existencia en red (borrador)

- Estado: **Borrador.** Se lanza con IT-406 integrada y D-T01 a D-T05 y D-T08 decididas (`dudas.md`).
- Programador: uno, carril I (INV servidor). Modelo: **Sonnet**.
- Rama / worktree: `iter/IT-nnn-inv-red` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (inventario, sincronización, migración compartida, volumen). Integración .NET
  obligatoria, ≤ 10 min por corrida local. Sin segunda revisión Opus (no mueve existencias); el revisor
  verifica que ningún evento ni tabla de red lleve costo salvo los del traspaso (RP-INV-07).

## Entrada
- Especificación: SPEC-INV-003 §4, §5.2, §5.3, §8 (dato viejo), §10 (existencia en red, volumen); SPEC-SYN-002
  §8.8 y §13.3 (con E-1 y E-2 de SC-033). Aprobada (DEC-239).
- Historias: US-INV-021. Criterios: AC-INV-14.
- Datos del negocio: `inv.red.minutos_atraso` y tiempos entre sucursales «pendiente de dato» (se declaran
  sin valor). Empresa y sucursales ficticias.

## Objetivo
Queda congelado el esquema y los eventos de toda la ola (L5) y funciona la existencia en red: cada
sucursal publica su disponible por lotes, la otra lo guarda con su fecha y el vendedor lo consulta.

## Alcance
- **Sí:**
  1. `inv/0006_traspasos_entre_sucursales.sql` (número al integrar): `inv_traspaso.sucursal_destino_id`,
     `solicitud_id`; `almacen_destino_id` nulo y CHECK nuevo (D-T08); tablas nuevas `inv_solicitud_red`,
     `inv_solicitud_red_linea`, `inv_solicitud_red_recibida` (D-T03), `inv_traspaso_entrante` (+ líneas),
     `inv_recepcion_red`, `inv_recepcion_red_linea`, `inv_existencia_red` (única `(empresa_id, sucursal_id,
     sucursal_origen_id, concepto_id)`, **sin columnas de costo**). Privilegios en `TablasDeInventarios.cs`.
  2. `Inventarios.Contratos/ExistenciaEnRed.cs` (nuevo): `IExistenciaEnRed.ConsultarAsync(conceptoIds)`.
  3. Eventos declarados en `DeclaracionInventarios.cs` con su carga **literal** de versión 1: los nuevos
     `inv.solicitud_red.registrada|cancelada|rechazada`, `inv.existencia.publicada`, y los extendidos
     `inv.traspaso.enviado|recibido|cerrado` (campos de §5.2). Solo los declara y prueba la forma; los
     publican IN2-IN5.
  4. Serie `inv.solicitud_red` (la usa IN2).
  5. Existencia en red: tarea `inv.existencia.publicar` por lotes (D-T04; parámetros técnicos);
     `AplicarExistenciaRed(sobre)` (D-T01) que guarda solo si `fechaCorte` es más nueva; `GET
     /api/v1/inv/existencia-red?conceptoId&q&sucursalId` con `hayExistencia`, `fechaCorte`, `antiguedadMin`,
     `estadoDato` y `disponibleEnRed`; `disponible` omitido para todos (D-T05). Sin costos; sin la propia sucursal.
  6. Parámetro `inv.red.minutos_atraso` declarado sin valor: sin valor, `estadoDato = "vigente"`.
  7. `Modulos/Inventarios/LEEME.md`; filas en `catalogo-api.md`, `catalogo-tablas.md`, `modelo-fisico.md`.
- **No:** solicitudes, envío, recepción, cierre (IN2-IN5); adaptador a SYN (IN6); pantallas; VEN y AUT.

## Reglas y criterios que aplica
BR-INV-002, 007; BR-SYN-004, 005; BR-AUT-006 (no prometer); BR-CORE-001, 002; RP-INV-07; DEC-004.

## Archivos reservados
Crea: `database/migrations/inv/0006_*`; `Inventarios.Contratos/ExistenciaEnRed.cs`; archivos nuevos
`ExistenciaRed*` en `Inventarios.Aplicacion` y `Inventarios.Api`; `Pruebas/{Integracion,Unitarias}/Inventarios/ExistenciaRed*`,
`EsquemaRed*`, `EventosRed*`.
Modifica: `Modulos/Inventarios/**` (`DeclaracionInventarios.cs`, `TablasDeInventarios.cs`, `InventariosModulo.cs`,
`TareasPeriodicasDeInventarios.cs`, `LEEME.md`); documentos: `catalogo-api.md`, `catalogo-tablas.md`,
`modelo-fisico.md` (filas `inv`), esta ficha. **Usa sin modificar** `Pruebas/Integracion/Sincronizacion/Central/EscenarioCentral.cs`.
Mecánicos permitidos: `Cuentas*`, `CuentasPorModuloPruebas`, `DeclaracionDeTablasPruebas`, `FoliosDeModulosPruebas`,
`LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`, `instalador/pruebas/probar-*`, pruebas que cuentan
migraciones y series.

Comprobación del coordinador: nadie tiene `Modulos/Inventarios/**` ni `migrations/inv/` (V1A-INV, OC de taller).

## Criterios comprobables (literales propios, L4)
1. `inv/0006` aplica sobre una base con traspasos de `inv/0002` y no cambia ninguno; un traspaso entre
   almacenes de la misma sucursal se sigue creando igual (prueba existente en verde).
2. `inv_existencia_red` no tiene ninguna columna cuyo nombre contenga `costo`, `precio` o `margen`.
3. Cada evento declarado tiene una prueba con su carga literal escrita a mano (L4); `inv.existencia.publicada`
   no tiene campos de costo; `inv.traspaso.enviado` tiene `sucursalDestinoId`, `solicitudId` y por línea
   `cantidadEnviada` y `costoEnvio`.
4. Sucursal S1 con concepto C1 (existencia 7, reservado 2) → la tarea publica un evento con
   `{ conceptoId: C1, disponible: 5, fechaCorte }`; sin cambios, la siguiente vuelta no publica nada.
5. 2,500 conceptos cambiados → varios eventos, ninguno con más conceptos que el tope técnico.
6. S2 aplica el sobre de S1 dos veces → una fila; un sobre con `fechaCorte` más vieja no la sobrescribe.
7. Sobre de una sucursal de **otra empresa** → no se guarda (`OtraEmpresa`).
8. `GET /inv/existencia-red?conceptoId=C1` en S2 → `sucursales: [ { sucursalId: S1, hayExistencia: true,
   fechaCorte, antiguedadMin, estadoDato: "vigente" } ]`, sin `disponible`, sin S2, sin costos (AC-INV-14).
9. Sin filas de otras sucursales con existencia → `disponibleEnRed: false`; sin dato de tiempo entre
   sucursales, el campo de tiempo no aparece.
10. Con `inv.red.minutos_atraso = 30` en la prueba y un corte de hace 31 min → `estadoDato: "atrasado"`.
11. `IExistenciaEnRed.ConsultarAsync([C1])` devuelve lo mismo que la ruta, sin costos.
12. Volumen (variable de entorno, fuera de la CI): 200,000 conceptos × 5 sucursales; consulta por código
    bajo el umbral de búsqueda de SPEC-AUT-001; `EXPLAIN` en el LEEME.
13. Build, formato, arquitectura e integración filtrada a `Integracion.Inventarios.` en verde, ≤ 10 min.

## Mutaciones que deben morir (DEC-110: inventario y contratos)
Publicar existencia sin restar reservado; sumar el tránsito al disponible; sobrescribir con un corte más
viejo; incluir la sucursal propia; devolver `disponible` a quien no debe; aceptar otra empresa.

## Riesgos
La migración es compartida y congela el esquema de cinco iteraciones: si IN2-IN5 descubren que falta una
columna, va en otra migración con número nuevo (nunca se edita `0006` integrada).

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
