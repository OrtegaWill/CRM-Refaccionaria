# IT-167 — Revisión

## Primera revisión

2026-12-04, HEAD `f20fa8a6`, modo acotado, ciclo 1 de 2. Solo lectura: no se compiló ni se corrieron pruebas (servidor cargado, por encargo).

**Veredicto: PASA.** Fusionar solo con la CI en verde (Linux y Windows) y la segunda revisión.

Rutas relativas a `refaccionarias-platform/src/backend/Modulos/Inventarios/`.

- **Reserva:** los 10 archivos del cambio contra la base común están reservados. Sin migración ni eventos nuevos.
- **Contrato:** `ajusteId` y `traspasoId` opcionales; 409 `.ya_registrado` (sufijo mapeado en `RespuestasApi.cs:169`); 404 `core.no_existe`; vacío o tomado fuera de la sucursal, 422 `core.datos_invalidos` (confirmado por el coordinador).
- **Concurrencia e idempotencia:** el duplicado secuencial sale antes del folio (`Inventarios.Aplicacion/Ajustes.cs:198`, `Traspasos.cs:183`); el simultáneo cae en la llave primaria (`Ajustes.cs:241`, `Traspasos.cs:223`) y se revierte con su folio (la prueba exige `siguiente = 2`, un documento, una línea, un evento y una bitácora). Misma clave y cuerpo: repite la respuesta.
- **Sin efectos:** la huella de la prueba cubre documentos, líneas, eventos, bitácora, movimientos, existencia y folio, también en el rechazo entre sucursales y empresas.
- **Aislamiento y permisos:** las consultas nuevas filtran `empresa_id` y `sucursal_id` de la sesión, con parámetros; el 422 no trae datos del documento; 401 y 403 probados.
- **Evidencia del programador (salidas en `/tmp/claude-0/pruebas-IT-167`):** 12/12 y 44/44 en verde. Posterior a la corrida, la unión con main solo cambió dos pruebas de `Transversales` en el servidor.
- **Mutaciones (no repetidas por mí; leídas en esas salidas):** cuatro corridas con fallas limpias, de 2, 4, 2 y 4 pruebas, que concuerdan con el reporte de la ficha.
- **Bloqueantes:** ninguno.
- **Menores:** (1) `Ajustes.cs:241`, `Traspasos.cs:223`: el comentario y `FOR SHARE` suponen lectura repetible, pero la operación corre en `ReadCommitted` (`Compartido/Datos/ConexionOperacion.cs:109`); es inofensivo. (2) Con solo `inv.ajuste.solicitar`, el identificador de un ajuste ajeno da 404 al consultar y 409 al enviar; IT-167b debe tratarlo. (3) `SolicitudesSinRespuestaPruebas.cs`: la prueba entre empresas cambia empresa y sucursal a la vez; no distingue que falte solo el filtro de empresa. (4) La prueba se nombra `BR_INV_009`, regla de movimientos por línea de origen, que solo se relaciona de lejos.
- **No verificado:** compilación, formato, arquitectura y pruebas sobre el HEAD por mi cuenta; batería completa y Windows (sin PR todavía).

Limpieza: sin procesos ni contenedores propios.
