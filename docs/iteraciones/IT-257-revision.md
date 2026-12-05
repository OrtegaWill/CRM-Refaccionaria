# IT-257 — Revisión acotada (ciclo 1 de 2), commit b34b3e96

**Veredicto: FALLA.**

## Bloqueante
- `Modulos/Automotriz/Automotriz.Aplicacion/CargaDePaquete.cs`, `AplicarPendientesAsync` (inserciones de vínculo, alterno y sinónimo con `NOT EXISTS`), con la llave de repetidos de `ValidadorDePaquete` (`llaves.Add`): dos filas del paquete con textos distintos para la misma llave natural pasan la validación y, al activar, se insertan ambas. Reproducido: `vinculos.csv` con `CON-1,PRB-0001` y `con-1,PRB-0001` carga `validada` y `activar` responde 500 (`ERR-INTERNO`). Esa versión ya no se puede activar. Es regresión: antes la segunda fila encontraba la primera. Por la misma causa se esperan el código secundario o de barras del mismo concepto (`BuscarPorCodigoAsync`) en vínculos y alternos, y claves de marca, modelo, tipo o parte existente que difieran solo en mayúsculas (500 al cargar por la única de `aut_version_pendiente`); estos casos no se reprodujeron.

## «Pendiente 1» (filas nuevas visibles antes de activar)
- No cumple la letra de DEC-213 («lo no versionado … marca, modelo, tipo de parte … se aplica solo al activar, descartar no deja rastro») ni SPEC-AUT-001 §5.1 líneas 147 y 149 («no cambia nada visible», «lo cargado es invisible»). La navegación (`NavegacionDeVehiculos.cs`) y las partes de referencia las muestran sin versión activa, y descartar no las retira.
- A favor de la lectura del programador: C-01 habla de que marca, modelo y tipo «cambian», su motivo es que nadie vea compatibilidades sin aprobar (eso se cumple) y la duda 2 de la especificación trata taxonomía y partes como acumulativas.
- Valoración: es una duda de negocio y la decide Ortega, no el programador. No la cuento como bloqueante, pero la enmienda de §5.1 no debe darla por decidida bajo DEC-213 sin esa confirmación.

## Comprobado
- Reserva: los cambios de los 4 commits están dentro; `catalogo-api.md` sin cambio.
- Aislamiento: `AplicarPendientesAsync` filtra por la empresa de la sesión y la versión propia.
- Pruebas `DEC_213_C_01` y `BR_AUT_005_sinonimos_vinculos`: pasan (compilación Release sin avisos). La prueba de reproducción `REV_` falla.

## No verificado
- Mutaciones: no corrí ninguna propia (la carga volvió a 17); las tres del reporte no se repitieron.
- Arquitectura, formato, batería completa y CI (no hay pull request).

## Aviso al coordinador
- Durante esta revisión apareció en `/root/wt/IT-257` el commit c09bf526 (segunda revisión) y cambios sin confirmar en `CargaDePaquete.cs` y `VersionesPruebas.cs`. No son míos, no los revisé ni los toqué.
- Limpieza: sin procesos ni contenedores propios. La copia `/tmp/claude-0/rev-IT257-r1` (con la prueba `REV_`) se conserva porque el encargo pide no borrar.
