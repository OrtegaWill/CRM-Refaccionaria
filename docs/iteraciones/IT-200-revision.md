# IT-200 — Revisión acotada (ciclo 1 de 2)

**Veredicto: NO PASA.** HEAD revisado `d905f05d`. Solo lectura: no se compiló, no se corrieron pruebas ni mutaciones y no hay CI que consultar (sin push). `Pruebas/Integracion/Fiscal/HistorialDelClientePruebas.cs` está modificado sin confirmar por otro agente; no se revisó.

## Comprobado por lectura, sin hallazgos

- Reserva: los archivos del diff contra main están en la reserva (con la ampliación).
- Contrato §14: cuatro rutas, campos multiparte, códigos 201/202, objeto y códigos de error; `claveExterna` solo de lectura; permisos de §14.3.
- `ter/0002`: columna y única por empresa sin distinguir mayúsculas; `ter_importacion` con empresa y sucursal de la sesión. Huella de la migración y cuentas (38 rutas, 8 permisos) actualizadas.
- Fronteras: TER usa CAT y CORE solo por contrato; `ListasPorClave` lee solo `cat_lista_precio` y `MonedasPorClave` solo `core_moneda`, con SQL parametrizado y filtro de empresa; comparación exacta, igual que la intercalación `utf8mb4_bin` de ambas claves. Nada fiscal nuevo en TER.
- Aislamiento: las consultas de planificación, aplicación y consulta filtran por empresa.
- D-12 C1: la sección apagada sale con `soloLectura` y respeta el permiso (CP-TER-52).

## Bloqueantes (Definition of Done §1: pruebas que faltan)

1. Caso 7 (DoD 7). `/ter/importaciones` no tiene prueba de repetición: `Pruebas/Integracion/Terceros/ImportacionDeTercerosPruebas.cs:42` usa siempre una clave nueva. Falta misma clave con igual y otro cuerpo, y archivo entre 1 y 5 MB (§14.8). El mecanismo común (`Anfitrion.Sucursal/Idempotencia/IdempotenciaMiddleware.cs`) toma el tope declarado por la ruta, pero nada lo demuestra aquí.
2. Caso 17 (DoD 3; IMP-6 «completa o sin aplicar nada»). Sin ninguna prueba: `Importaciones.cs:259` (`CerrarInterrumpidasAsync`), retomar la carga en cola (`:284`) y `fallida` tras tres fallos (`:348`).
3. Caso 15 (DoD 3). La reversión por llave tomada a media aplicación (`AplicadorDeImportacion.cs:39-43`, `Importaciones.cs:165`) no se ejerce nunca; incluye clasificar la columna por el texto de la excepción y cerrar la carga desde otra operación con la transacción aún abierta. Además, la ficha declara que un alta anterior a la aplicación se resuelve por la regla 2 (coherente con §14.5): el coordinador o el aprobador debe tramitarlo contra el texto del caso 15 (DoD 16).
4. Caso 8, genérico con FIS (DoD 2; DEC-115 punto 8). `PlanDeImportacion.cs:206` (`Resoluble`) no tiene prueba con un identificador genérico en dos filas.
5. Caso 12 (DoD 2; BR-TER-005, caso en que se incumple). `PlanDeImportacion.cs:432` sin prueba. Al menos: una fila con el nombre (y otra con el identificador genérico) del público en general no cambia la ficha.

## No bloqueantes

- Caso 19 (medición de 50,000 filas, §14.9): no es condición de la DoD, pero queda pendiente antes de cerrar la ola; lo decide el coordinador.
- IMP-6 se prueba con `FilasInmediatas=2` y 3 filas, no con 5,001 (caso 16); aceptable como equivalente.
- DoD 6 y 8: sin prueba de 403 en los tres `GET` ni de bitácora de «cambio» con valores anteriores.
- Un archivo de más de 5 MB + 4096 bytes probablemente no llega a `archivo_demasiado_grande` (lo corta el límite de la petición); sin verificar.
- §14 de la especificación aún dice «Propuesta, pendiente de aprobación» pese a DEC-207; §14.13 pendiente (fuera de reserva, DoD 16 y 17).

## No verificado

Compilación, pruebas, Arquitectura, formato, las mutaciones declaradas en la ficha y la prueba de Fiscal en ajuste.

Limpieza: sin procesos ni contenedores propios.

# IT-200 — Revisión acotada (ciclo 2 de 2)

**Veredicto: PASA.** HEAD revisado `df1a9c2c`; cambios del ciclo en `fd836960`, sin cambios posteriores en esos archivos. IT-203 no se repitió. Solo lectura: sin compilar, sin pruebas ni mutaciones; la CI queda pendiente.

## Comprobado por lectura

- Caso 7 (`ImportacionDeTercerosFallasPruebas.cs:36`): misma clave con igual y otro cuerpo, archivo de más de 1 MB.
- Casos 8 con FIS y 12 (`:78`): genérico en dos filas; público en general sin cambio por nombre, genérico y clave.
- Caso 15 (`:131`): alta sin confirmar a media aplicación, inmediata y en cola; falla completa en la fila 4.
- Caso 17 (`:160`, `:182`): inmediata `fallida`, cola retomada, tres fallos sin nada a medias. El paro se simula por estado en la base.
- Huella de otra empresa (`:57`): `simulacion_requerida` y nada escrito.
- Reintento (`Importaciones.cs:192-221`): reabrir exige id, empresa, sucursal, autor, huella, carga real, `fallida` y el detalle propio del bloqueo, en un solo UPDATE; no reabre una carga ajena ni una aplicada, y de dos reenvíos solo uno la toma. No se aplica dos veces: el detalle solo se escribe cuando la excepción ya revierte la transacción principal, y `ConcluirAsync` va dentro de ella.
- Moneda (`Condiciones.cs:135`, `MonedasPorClave.cs:9`): activa y general o de la empresa; los dos UPDATE filtran `empresa_id`; prueba en `:254`.
- Archivos del ciclo dentro de la reserva (los dos `MonedasPorClave.cs` son los nuevos de IT-200).

## No bloqueantes

- `Importaciones.cs:132-137`: si al reintentar tras un bloqueo la nueva planificación trae errores, el `id` ya existe y responde «Ya se usó» en vez de los errores por fila. No aplica nada.
- Siguen pendientes el caso 19, §14.13 y tramitar el texto del caso 15 (coordinador).

## No verificado

Compilación, pruebas, Arquitectura, formato y las tres mutaciones declaradas.

Limpieza: sin procesos ni contenedores propios.
