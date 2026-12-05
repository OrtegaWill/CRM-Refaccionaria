# IT-247 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA.** HEAD revisado `8a94a7d9` contra `origin/main` `569315ab`. La fusión sigue condicionada a la CI en verde (Windows y Linux).

## Comprobado
- **Reserva:** 8 archivos, todos reservados; en SPEC-CORE-002 solo la nota del paso 4 de §6.
- **N-08** (`Inventarios.Aplicacion/ProcesosAbiertos.cs:25-26`): ajustes `solicitado` y negativos `pendiente`, con `empresa_id` parametrizado y de todas las sucursales. Prueba: `ProcesosAbiertosDeInventariosPruebas.cs:72-108`.
- **N-10** (`Inventarios.Aplicacion/Reposicion.cs:219`): unión con `inv_almacen` por id, empresa y sucursal, `activo = 1`; lista, total y `IResurtido` salen de la misma consulta. Prueba: `ReposicionPruebas.cs:112-146`.
- **Aislamiento:** empresa y sucursal salen de la sesión; sin texto del cliente concatenado. Sin rutas, permisos, eventos ni migraciones nuevos.
- **Alcance:** coincide con DEC-212 (N-08 A y N-10 A); sin secretos ni datos reales.
- **Pruebas:** corrida propia sin compilar (`--no-build`, binarios Release posteriores a los fuentes) de `ProcesosAbiertosDeInventariosPruebas|ReposicionPruebas`: 5/5.

## Mutaciones
No ejecutadas por el revisor (encargo sin compilar). Por lectura, cada una de las cuatro de la ficha tiene una aserción que fallaría; el programador reporta 4/4 muertas.

## No verificado por el revisor
Compilación, formato, Arquitectura (el programador reporta 349/349), `SugerenciaDeCompraPruebas`, `PlataformaSinExtensionesPruebas` y la batería completa: quedan para la CI (la rama no tiene pull request).

## Hallazgos
Bloqueantes: ninguno. Menores: ninguno.

Limpieza: sin procesos ni contenedores propios.
