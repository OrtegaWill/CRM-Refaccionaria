# IT-nnn (SYN-03) — Aplicación en el central y cola de revisión (borrador)

- Estado: **Borrador.** Se lanza con SYN-02 revisada (encadenada). Contratos de T-e ya en `main` por SYN-01.
- Programador: uno, carril S. Modelo: **Opus** (concurrencia y atomicidad por operación).
- Rama / worktree: `iter/IT-nnn-syn-aplicacion` / `/root/wt/IT-nnn` (sobre la rama de SYN-02)
- Clasificación: **compleja** (transacciones de varias tablas, concurrencia, dinero e inventario). Integración obligatoria. Segunda revisión con Opus.

## Entrada
- Especificación: SPEC-SYN-002 §8.3, §8.4, §9.2, §7.2 (con T-e), principio 6 de §4 («el central copia, no recalcula»).
- Requisitos: FR-SYN-009. Pruebas: CP-SYN-63, 64, 65.
- Datos del negocio: ninguno. Los aplicadores reales de VEN, POS e INV son de V1A-VEN, V1A-POS y V1A-INV; aquí se usa el módulo de prueba (`ModuloDeMostradorDePrueba` o uno nuevo solo de pruebas).

## Objetivo
El central aplica en orden lo recibido de cada sucursal, operación por operación y de forma atómica; lo
que no puede aplicar espera o va a revisión sin detener lo demás, y una persona lo resuelve con nota.

## Alcance
- **Sí:**
  1. `syn/0013`: `syn_revision` (operación, motivo, intentos, resolución, quién, cuándo, nota) y `aplicado_hasta` por sucursal si no existe.
  2. Aplicador: una tarea por sucursal (candado por sucursal); sucursales en paralelo; orden de secuencia; unidad = todos los eventos con el mismo `operacionId`, en una transacción que abre SYN; conversores de versión en cadena antes del aplicador del módulo.
  3. Resultados (T-e): `Falta` → `enEspera` y reintento al aplicar las siguientes; pasadas `syn.aplicacion.horas_en_espera` (24 h de prueba) o `Error` → `enRevision`; `OtraEmpresa` → `enRevision`, alerta (T-d) y nada escrito.
  4. Una operación detenida solo detiene a las posteriores que comparten alguna `Clave` (documento o registro); las demás siguen.
  5. Sin eco: en el central, lo aplicado no escribe en `syn_bandeja_salida`.
  6. Casos de uso de la cola (§8.4): reintentar; resolver con nota obligatoria y bitácora; descartar solo eventos informativos. Las rutas son del portal (SYN-003).
  7. `aplicadoHasta` en las respuestas de latido y eventos.
- **No:** aplicadores reales de módulos; orden `reenviarRegistro` (SYN-06); rutas y pantallas del portal; línea base.

## Reglas y criterios que aplica
BR-SYN-004, BR-CORE-001/002/003; §4 principios 4, 5 y 6; NFR-SIN-01 (atraso medido, no se fija nuevo número).

## Archivos reservados
`src/backend/Modulos/Sincronizacion/**`; `src/backend/Anfitrion.Central/**`; `database/migrations/syn/0013_*.sql` (número al integrar); `src/backend/Pruebas/{Integracion,Unitarias}/Sincronizacion/**`; `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs`; filas syn de `catalogo-tablas.md` y `modelo-fisico.md`; esta ficha.
Mecánicos permitidos: contadores y huellas (`Cuentas*`, `ModulosDeNegocioPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`, `instalador/pruebas/*`, las que cuentan migraciones). Si hace falta tocar `Core.Contratos/Sincronizacion.cs`, detenerse y avisar (contrato congelado en SYN-01).

## Criterios comprobables (con `EscenarioCentral` y el módulo de prueba; literales propios)
1. CP-SYN-63: una «venta» de prueba con tres líneas y un pago (5 eventos, una operación); falla inyectada después del tercer evento aplicado → en el central no hay ninguna de sus filas; al reanudar, las cinco.
2. Aplicar dos veces la misma operación (forzando el reproceso) → mismas filas, mismo saldo de prueba.
3. CP-SYN-64: la operación 2 en revisión sobre el documento D1; las operaciones 3 a 10 sobre D2…D9 se aplican; la 11 sobre D1 queda detrás de la 2.
4. CP-SYN-65: un evento que cita un producto ficticio de otra organización → `enRevision` con motivo de identificador ajeno, renglón de alerta y ninguna fila escrita aunque el producto exista.
5. Referencia que llega después: la operación 5 cita un registro que crea la 7 → 5 queda `enEspera`, se aplica tras la 7; con el reloj + 25 h sin llegar → `enRevision`.
6. Conversor: un evento en versión 1 con conversor a 2 → el aplicador recibe la versión 2 (literal del cuerpo convertido en la prueba).
7. Dos sucursales ficticias se aplican en paralelo; carrera con barrera: dos aplicadores de la misma sucursal → uno solo trabaja, ninguna operación aplicada dos veces.
8. Sin eco: después de aplicar 1 000 eventos, `syn_bandeja_salida` del central tiene 0 filas.
9. Revisión: resolver sin nota → rechazo; con nota → renglón de bitácora con quién y la nota; descartar un evento de dinero, inventario o documento → rechazo; uno informativo → se descarta.
10. `aplicadoHasta` del latido = última secuencia aplicada sin hueco.
11. `dotnet build`, `format`, integración `Integracion.Sincronizacion.` en verde, ≤ 10 min.

## Advertencias (obligatorias)
- **Contadores, huellas, rutas, series y permisos:** todo permiso, ruta, tabla, migración, serie o evento nuevo se refleja en las pruebas que los cuentan (`Cuentas*` y `CuentasPorModuloPruebas`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas` [`SegundoPermisoPorRuta`], `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1`, las que cuentan migraciones) y en la CI (el grupo «sincronizacion» ya filtra `Integracion.Sincronizacion.`; no se toca). Reconciliar con `main` antes de entregar.
- **Carreras deterministas con barrera** (lección IT-398): `TaskCompletionSource`, `Barrier` o un candado sostenido; nunca `Task.Delay` ni repetir hasta que salga; se afirma el resultado exacto.
- MySQL compartido: una base de central por clase de prueba, borrada al terminar; `SET SESSION`, nunca `SET GLOBAL`.

## Mutaciones que deben morir (DEC-110)
Aplicar sin agrupar por operación; no comparar la empresa de las referencias; detener todas las operaciones por una en revisión; publicar eco en el central; permitir descartar dinero, inventario o documentos; aplicar fuera de orden de secuencia; resolver sin nota.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
