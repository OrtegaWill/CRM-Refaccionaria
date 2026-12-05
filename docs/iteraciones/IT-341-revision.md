# Revisión acotada conjunta de IT-336 e IT-341 (2026-12-05, commit ba50c786)

## IT-336: PASA
- Cambio dentro de la reserva (prueba nueva y ficha), sin código de producto.
- El `Skip` ya no existe en `CriteriosLiteralesE1AutomotrizPruebas.cs` y su prueba de reanudación está en verde junto con IT-341.

## IT-341: PASA
- Reserva: `Versiones.cs`, `CargaEnSegundoPlano.cs` (solo comentario), LEEME de AUT, la prueba y la ficha. Sin migración.
- Sin duplicar: `Versiones.cs:172-181` no toca `filas_procesadas`, resumen ni marcas; la prueba comprueba resumen, marcas y duplicados (SPEC-AUT-001 §5.1, AC-AUT-04).
- Doble reanudación: cerrojo `version` en la transacción de la carga (`Versiones.cs:85`) con `ReadCommitted`; el segundo la ve `cargando`. Probado en secuencia, no en paralelo (revisado por lectura).
- Permiso y bitácora: la ruta no cambia (`RutasDeVersiones.cs:25`, `aut.catalogo.importar`, idempotente); bitácora `reanudar`.
- Aislamiento: búsqueda y `UPDATE` filtran por `empresa_id` de la sesión.
- Pruebas: `probar.sh` filtrado (CriteriosLiteralesE1Automotriz, CargaEnSegundoPlano, Automotriz.Versiones), 30 de 30, sin omitidas; compilación Release sin avisos.
- Mutación propia: reanudar con `filas_procesadas = 0` muere (esperaba 3613, obtuvo 0). La otra (devolver la incompleta sin reanudar) no se repitió; vale la evidencia del programador.

## Observaciones (no bloquean)
- Los lotes reanudados se siguen atribuyendo a `creado_por` (`CargaEnSegundoPlano.cs`, `ProcesarSiguienteAsync`); quien reanuda queda en la bitácora `reanudar`.
- Defecto previo anotado en el LEEME: cambiar `FilasPorLote` a media carga deja la versión `cargando` sin avanzar.
- Pendiente fuera de la reserva: fila AC-AUT-04 de la matriz de trazabilidad.
- Batería completa, Linux y Windows: quedan a cargo de la CI.

Limpieza: sin procesos ni contenedores propios.
