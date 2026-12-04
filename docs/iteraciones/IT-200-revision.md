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
