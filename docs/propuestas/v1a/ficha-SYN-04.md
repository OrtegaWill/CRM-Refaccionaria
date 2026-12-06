# IT-nnn (SYN-04) — Línea base «adoptar» y conciliación diaria (borrador)

- Estado: **Borrador.** Se lanza con SYN-03 revisada (encadenada) y **T-h aceptada** (ADR que complementa ADR-009). Contratos de T-g ya en `main` por SYN-01.
- Programador: uno, carril S. Modelo: Sonnet; Opus si el coordinador la juzga grande.
- Rama / worktree: `iter/IT-nnn-syn-linea-base` / `/root/wt/IT-nnn` (sobre la rama de SYN-03)
- Clasificación: **compleja** (lectura consistente, totales de dinero e inventario, concurrencia con ventas en curso). Integración obligatoria. Segunda revisión con Opus.

## Entrada
- Especificación: SPEC-SYN-002 §8.6 pasos 1 a 5 (el 6, versión 1 y propiedad, es SYN-05), §8.10, §7.1 (línea base y conciliaciones), §15 T1.
- Historias: US-SYN-012. Requisitos: FR-SYN-010, NFR-SIN-02. Pruebas: CP-SYN-71.
- Datos del negocio: ninguno. Límite de velocidad de subida: D-02, «pendiente de dato» (parámetro sin tope por omisión). Hora de la conciliación: parámetro técnico.
- Los exportadores reales son de cada módulo (V1A-K1, V1A-INV, V1A-VEN, V1A-POS…); aquí, el módulo de prueba.

## Objetivo
Una sucursal que ya opera sube su historia al central como línea base, con un corte exacto que no pierde
ni repite ninguna venta en curso; el central compara totales por módulo y solo acepta si cuadran. Cada
noche, la conciliación comprueba que lo aplicado es igual a lo de la sucursal.

## Alcance
- **Sí:**
  1. `syn/0014`: línea base (identificador, corte, estado, partes con resumen) y `syn_conciliacion` (§6). Nombres al integrar.
  2. Sucursal: `TomarLineaBase` — lectura consistente; el **corte** es la última secuencia confirmada leída en esa misma lectura; cada `IExportadorDeLineaBase` exporta en partes; subida reanudable por parte con resumen y con el límite de velocidad parametrizado.
  3. Central: `POST /linea-base`, `PUT /linea-base/{id}/partes/{n}` (resumen; parte repetida igual se confirma), `POST /linea-base/{id}/cerrar` → carga con `CargarAsync` (T-g) y compara `TotalesAsync` por módulo; si no cuadra, queda rechazada con las diferencias y se puede repetir.
  4. Tras aceptar, el envío empieza en corte + 1 (`recibido_hasta = corte`). Antes de la versión 1 (SYN-05), abandonar no deja efecto en la sucursal.
  5. Conciliación: tarea nocturna de la sucursal con los totales del día local cerrado; `POST /conciliaciones` → `{ diferencias }`; diferencia sin eventos pendientes → alerta (T-d); con pendientes, se marca y se repite.
- **No:** cerrar la edición de datos de empresa en la sucursal (V1A-K2; aquí solo el estado del enlace); versión 1 y paso de propiedad (SYN-05); exportadores reales; pantallas del portal.

## Reglas y criterios que aplica
NFR-SIN-02 («cero perdidas, cero duplicadas»), NFR-SIN-03, BR-CORE-001/002, §4 principios 3 y 6.

## Archivos reservados
`src/backend/Modulos/Sincronizacion/**`; `src/backend/Anfitrion.Central/**`; `database/migrations/syn/0014_*.sql` (número al integrar); `src/backend/Pruebas/{Integracion,Unitarias}/Sincronizacion/**`; `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs`; filas syn de `catalogo-api.md`, `catalogo-tablas.md` y `modelo-fisico.md`; esta ficha.
Mecánicos permitidos: contadores y huellas (`Cuentas*`, `ModulosDeNegocioPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`, `instalador/pruebas/*`, las que cuentan migraciones). Otro archivo: detenerse y avisar.

## Criterios comprobables (con `EscenarioCentral`; literales propios)
1. CP-SYN-71, carrera con barrera: la lectura consistente se abre mientras 20 «ventas» de prueba están detenidas antes de confirmar; se liberan después de anotar el corte. Resultado: cada venta está **o** en la línea base (secuencia ≤ corte) **o** en los eventos (> corte), ninguna en las dos ni en ninguna; totales del central = totales de la sucursal.
2. Corte: es igual a la última secuencia confirmada vista dentro de la misma lectura (no `MAX` fuera de ella).
3. Subida cortada en la parte 3 de 5 → al reanudar se envían solo 3, 4 y 5. Una parte con resumen distinto → rechazo y no se carga.
4. Totales distintos en un módulo (inyectado) → `cerrar` responde las diferencias por módulo y la línea base no se acepta; repetir desde cero con totales iguales → aceptada.
5. Abandonar antes de aceptar → la sucursal vende igual y su bandeja no cambia.
6. Tras aceptar, el primer lote enviado empieza en corte + 1.
7. Conciliación con todo aplicado → `diferencias` vacío; con un evento quitado del central y sin pendientes → diferencia del módulo y renglón de alerta; con eventos pendientes de aplicar → sin alerta, marcada para repetirse.
8. El día local de la conciliación usa la zona de la sucursal o, si no la hay, la de la empresa (§6, T6); prueba con una zona ficticia distinta a UTC.
9. `dotnet build`, `format`, integración `Integracion.Sincronizacion.` en verde, ≤ 10 min.

## Advertencias (obligatorias)
- **Contadores, huellas, rutas, series y permisos:** todo permiso, ruta, tabla, migración, serie o evento nuevo se refleja en las pruebas que los cuentan (`Cuentas*` y `CuentasPorModuloPruebas`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas` [`SegundoPermisoPorRuta`], `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1`, las que cuentan migraciones) y en la CI (el grupo «sincronizacion» ya filtra `Integracion.Sincronizacion.`; no se toca). Reconciliar con `main` antes de entregar.
- **Carreras deterministas con barrera** (lección IT-398): `TaskCompletionSource`, `Barrier` o un candado sostenido; nunca `Task.Delay` ni repetir hasta que salga; se afirma el resultado exacto.
- MySQL compartido: una base de central por clase de prueba, borrada al terminar; `SET SESSION`, nunca `SET GLOBAL`.

## Mutaciones que deben morir (DEC-110)
Tomar el corte fuera de la lectura consistente; aceptar una parte con resumen distinto; aceptar con totales distintos; empezar el envío en el corte y no en corte + 1; conciliar sin mirar los pendientes.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
