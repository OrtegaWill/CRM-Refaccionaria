# IT-nnn (SYN-02) — Latido, envío y recepción idempotente (borrador)

- Estado: **Borrador.** Se lanza con SYN-01 revisada (encadenada) y T-c, T-d, T-k decididas.
- Programador: uno, carril S. Modelo: Sonnet.
- Rama / worktree: `iter/IT-nnn-syn-envio` / `/root/wt/IT-nnn` (sobre la rama de SYN-01)
- Clasificación: **compleja** (concurrencia, idempotencia, datos de dinero e inventario en tránsito). Integración obligatoria. Segunda revisión con Opus (DEC-170).

## Entrada
- Especificación: SPEC-SYN-002 §7.1 (latido, eventos y su tabla de errores), §8.1, §8.2, §9.3 (días sin internet, disco, reloj), §12 (parámetros de prueba).
- Historias: US-SYN-011. Requisitos: FR-SYN-008, NFR-SIN-02. Pruebas: CP-SYN-61, 62, 73; PS-55.
- Datos del negocio: ninguno. Parámetros de §12 (60 s, 500 eventos o 1 MB, 1 h, 90 días, 120 s): «valores de prueba, revisables; ninguno es dato del negocio».

## Objetivo
Lo que se escribe en la bandeja de la sucursal llega al central una sola vez, en orden y sin huecos; el
central sabe cuándo habló cada sucursal y qué le falta; nada sin confirmar se purga.

## Alcance
- **Sí:**
  1. `syn/0012`: `syn_bandeja_entrada` (llave primaria `id`; única sucursal-época-secuencia; resumen SHA-256; estados de §6) y `syn_estado_sucursal`; en `syn_enlace`, `recibido_hasta`, `purgable_hasta`, última llamada correcta, si no quedaron en `0011`.
  2. Tarea de envío, una por servidor (candado): despierta cada intervalo y cuando hay eventos; lee desde `recibido_hasta + 1`; lote hasta el tope; **nunca parte una operación** salvo que sola exceda; ante falla, espera creciente con tope y azar; respeta `Retry-After`.
  3. Latido aparte (§7.1): actualiza `syn_estado_sucursal` (versión, secuencia, pendientes, disco, respaldo, desfase del reloj); desfase > `syn.reloj.desfase_maximo_segundos` → marca y bitácora en los dos lados (T-d).
  4. `POST /eventos` en el central con cada error de la tabla de §7.1 y la conducta de la sucursal ante cada uno (dejar de enviar, reenviar desde `recibidoHasta + 1`, partir a la mitad ante 413, conservar todo ante 422 de versión).
  5. Recepción §8.2: identidad de **cada** evento; hueco → 409 sin guardar nada; inserción en una transacción; repetido con el mismo resumen → se confirma sin tocar nada; misma secuencia con otro evento → 409 `syn.lote.secuencia_usada` y se detiene el envío. El resumen se calcula sobre el cuerpo **leído de la base** (§7.3).
  6. Purga: solo `enviado`, más viejo que la conservación **y** con secuencia ≤ `purgable_hasta` (T-c: 0 hasta que haya respaldo verificado del central). Sin central, como hoy.
  7. `GET /syn/estado`: valores de `central` según T-k.
- **No:** aplicar (SYN-03); época de restauración (SYN-08; aquí solo se compara con la vigente); flujo de cambios; versiones; pantallas.

## Reglas y criterios que aplica
BR-SYN-004 (idempotencia), BR-SYN-005, BR-CORE-001/002; NFR-SIN-02; principios 1, 2 y 4 de §4.

## Archivos reservados
`src/backend/Modulos/Sincronizacion/**`; `src/backend/Anfitrion.Central/**`; `database/migrations/syn/0012_*.sql` (número al integrar); `src/backend/Pruebas/{Integracion,Unitarias}/Sincronizacion/**`; `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs`; filas syn de `catalogo-api.md`, `catalogo-tablas.md` y `modelo-fisico.md`; esta ficha.
Mecánicos permitidos: contadores y huellas (`Cuentas*`, `ModulosDeNegocioPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`, `instalador/pruebas/*`, las que cuentan migraciones). Otro archivo: detenerse y avisar. La CI no se toca.

## Criterios comprobables (con `EscenarioCentral`; literales propios)
1. 1 200 eventos ficticios en 300 operaciones de 4 → llegan en lotes ≤ 500; ninguna operación queda partida entre dos lotes; `recibidoHasta = 1200`.
2. CP-SYN-61: respuesta perdida tras guardar; el reenvío idéntico responde 200 y el central tiene 1 200 filas, no más.
3. CP-SYN-62: lote con `desde = recibidoHasta + 2` → 409 `syn.lote.hueco` con `recibidoHasta`; ninguna fila nueva; la sucursal reenvía desde `recibidoHasta + 1`.
4. PS-55: un lote de 10 con uno de otra sucursal → 403 `syn.enlace.identidad_distinta`, ninguna fila de las 10 y renglón de alerta.
5. Misma secuencia con otro `id` → 409 `syn.lote.secuencia_usada`; la sucursal deja de enviar (la siguiente vuelta no llama a `/eventos`).
6. Época distinta → 409 `syn.lote.epoca` con `epocaVigente`. Enlace suspendido → 403 y la sucursal sigue vendiendo (una venta del módulo de prueba confirma).
7. 413 → la sucursal parte el lote a la mitad y termina de enviar. 503 con `Retry-After: 30` → no vuelve a llamar antes de 30 s del reloj de la prueba.
8. Carrera con barrera: el mismo lote en dos peticiones simultáneas → filas exactamente una vez; dos tareas de envío en el mismo servidor → una sola llama.
9. Resumen: un cuerpo cuyas claves MySQL reordena se confirma como repetido igual (no como «otro contenido»).
10. CP-SYN-73: eventos `pendiente` de más de 90 días con el reloj adelantado → la purga no los borra; `enviado` con secuencia > `purgable_hasta` → tampoco.
11. Latido con el reloj de la sucursal 121 s adelantado → marca de desfase y bitácora en los dos lados; con 119 s, nada.
12. Volumen (§12): 120 000 eventos ficticios se reciben sin error; el tiempo se reporta, no se fija meta (la especificación no la da).
13. `dotnet build`, `format`, integración `Integracion.Sincronizacion.` en verde, ≤ 10 min.

## Advertencias (obligatorias)
- **Contadores, huellas, rutas, series y permisos:** todo permiso, ruta, tabla, migración, serie o evento nuevo se refleja en las pruebas que los cuentan (`Cuentas*` y `CuentasPorModuloPruebas`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas` [`SegundoPermisoPorRuta`], `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1`, las que cuentan migraciones) y en la CI (el grupo «sincronizacion» ya filtra `Integracion.Sincronizacion.`; no se toca). Reconciliar con `main` antes de entregar.
- **Carreras deterministas con barrera** (lección IT-398): `TaskCompletionSource`, `Barrier` o un candado sostenido; nunca `Task.Delay` ni repetir hasta que salga; se afirma el resultado exacto.
- MySQL compartido: una base de central por clase de prueba, borrada al terminar; `SET SESSION`, nunca `SET GLOBAL`.

## Mutaciones que deben morir (DEC-110)
Confirmar antes de guardar; saltar un hueco; purgar sin mirar el estado o `purgable_hasta`; aceptar un lote con un evento ajeno; partir una operación entre lotes; calcular el resumen sobre el cuerpo recibido y no el leído; ignorar `Retry-After`.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
