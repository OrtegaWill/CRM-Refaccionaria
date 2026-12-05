# IT-257, segunda revisión (DEC-170: datos e importación versionada)

Revisor, 2026-12-04, sobre b34b3e96 (4 commits desde daf6423e). Solo lectura del diff, la ficha y los archivos tocados.

**Veredicto: NO PASA.**

## Falla
1. **Regresión al cargar: el padre de un tipo propio ya existente se busca antes de crear los tipos nuevos.**
   `Modulos/Automotriz/Automotriz.Aplicacion/CargaDePaquete.cs:743` resuelve `padre` con `IdAsync` dentro del primer recorrido de `tiposParte.csv`.
   Si el padre es un tipo **nuevo** que viene **más abajo** en el mismo archivo, aún no existe y `IdAsync` (`:671`) lanza
   «El paquete validado trae una referencia que ya no existe.»: un paquete validado no se puede cargar (síncrona: error; segundo plano: el lote falla).
   Antes del cambio los padres se asignaban en un segundo recorrido, después de crear todos (`:760`, que ahora solo cubre `creados`).
   La prueba `DEC_213_C_01_…` no lo ve porque `TIPO-PADRE` va antes de `TIPO-PRUEBA` (`VersionesPruebas.cs:401`).
   Falta: resolver el padre de los propios después de crear los nuevos, y una prueba con el hijo existente antes del padre nuevo.

## Comprobado sin hallazgos
- Transacción: `AplicarPendientesAsync` corre dentro de la operación de activar, bajo el cerrojo `version` (`Versiones.cs:200,242`); los pendientes se escriben en la transacción del lote, con avance verificado bajo cerrojo (`CargaEnSegundoPlano.cs:205-222`), sin doble aplicación al reanudar.
- Versiones concurrentes o fuera de orden: una sola versión pendiente por empresa (`Versiones.cs:106`) y activar exige `validada`; los pendientes de una descartada no se leen nunca.
- Llave natural: las filas repetidas en el paquete se rechazan al validar (`CargaDePaquete.cs:75`); al activar, UPDATE antes de INSERT … NOT EXISTS, con índices únicos de respaldo en vínculo, alterno y sinónimo (`aut/0001:318,348,458`). Sin pérdida ni duplicado.
- Privilegios: `aut_version_pendiente` Leer|Insertar basta (el UPDATE multitabla solo la lee); `aut_sinonimo` ahora declara Actualizar.
- Migración `aut/0003`: solo crea la tabla, con FK a la versión y único (versión, tabla, fila); no toca datos existentes.
- Aislamiento: toda escritura de `AplicarPendientesAsync` filtra o asigna `empresa_id = @e` de la sesión; la tabla pendiente se alcanza por versión propia.

## No verificado
- No corrí pruebas: carga del servidor en 12-13 (`uptime`, regla 9) y encargo de solo lectura. La CI decide la regresión.

Limpieza: sin procesos ni contenedores propios.
