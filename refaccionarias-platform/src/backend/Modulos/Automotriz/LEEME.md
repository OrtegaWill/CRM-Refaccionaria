# Módulo AUT (catálogo automotriz y compatibilidad)

Contrato: SPEC-AUT-001 §5.1 y sus precisiones (DEC-130), DEC-123, DEC-127, SC-014. IT-048 partes 1 y 2 (esta); la parte 3 es la búsqueda y la carga en segundo plano.

## Rutas (`/api/v1/aut`), todas con la empresa de la sesión
| Grupo | Rutas | Permiso |
|---|---|---|
| Navegación | `GET vehiculos/marcas`, `vehiculos/modelos`, `vehiculos/configuraciones`, `tipos-parte`, `partes-referencia` | `cat.producto.consultar` (de CAT) |
| Aplicaciones | `GET aplicaciones` (y `/{id}`), `POST`, `PUT /{id}`, `POST /{id}/revisar` | `aut.compatibilidad.revisar` |
| Referencias | `GET/POST referencias-cruzadas`, `PUT /{id}` | `aut.compatibilidad.revisar` |
| Vínculos y alternos | `GET/POST/PUT vinculos`, `numeros-alternos` | `aut.compatibilidad.revisar` |
| Versiones | `POST versiones` (multiparte `archivo` y `numero`; 201 nueva, 200 repetida), `GET versiones`, `GET versiones/{id}` (errores paginados), `POST versiones/{id}/activar`, `POST versiones/{id}/descartar` | `aut.catalogo.importar` |
| Unidad | `GET/PUT unidades/{unidadId}/vehiculo` | `ter.unidad.administrar` (de TER) |

Sin `DELETE` (405). Toda escritura lleva `Idempotency-Key`, versión optimista, bitácora y evento en la misma transacción.

## Reglas que el código fija
- **Una sola función normaliza números:** `Dominio/NormalizadorNumeroParte`. La base guarda original y normalizado; la comparación es binaria. Nadie más normaliza.
- **Alcance:** `empresa_id` NULL = plataforma (visible a todas, solo lectura); `alcance_clave` (columna generada) hace única la llave natural aunque `empresa_id` sea nulo. Toda consulta usa `SqlDeAutomotriz.Visible`.
- **Efectiva** (`SqlDeAutomotriz.Efectiva` + `UnirVersionActiva`): vigente y, o captura manual (`version_desde` NULL), o el rango `version_desde..version_hasta` contiene el número de la versión activa del alcance. Las partes 2 y 3 usan estos mismos fragmentos.
- **Motor (BR-AUT-002):** aplicar una parte cuyo tipo depende del motor a una configuración sin motor es 422 `aut.configuracion.motor_requerido` con `motores`.
- **Revisión:** captura manual nace sin revisar; cambiar posición o lado la devuelve a sin revisar; revisar guarda quién y cuándo.
- **Referencias:** una fila por par (sin filas espejo). `equivalente` es bidireccional y (A,B)=(B,A); `sustitucion` es `origenADestino` (el destino sustituye al origen) y sin ciclos. Los ciclos se serializan con el cerrojo `aut_cerrojo` por empresa.

## Contratos
Ofrece: `ICompatibilidad` (parte 3), permisos y eventos de `DeclaracionAutomotriz`. Usa: `IConceptos` (CAT), `IUnidades` (TER), `IUsuarios` (CORE), `IExistencias` (INV, opcional). Nunca lee tablas de otro módulo.

## Tablas (`database/migrations/aut/0001`)
`aut_marca_vehiculo`, `aut_modelo_vehiculo`, `aut_configuracion`, `aut_tipo_parte`, `aut_parte_referencia`, `aut_aplicacion`, `aut_vinculo_concepto`, `aut_numero_alterno`, `aut_referencia_cruzada`, `aut_regla_normalizacion`, `aut_sinonimo`, `aut_version_catalogo`, `aut_version_error`, `aut_unidad_vehiculo`, `aut_cerrojo`. Semillas vacías (marcas, motores, ceros por marca y sinónimos son del cliente). Índices pensados para 1,000,000 de aplicaciones y 500,000 referencias: `(configuracion_id, tipo_parte_id, version_desde)`, `(parte_referencia_id, configuracion_id)`, un índice por extremo de la referencia, `(numero_normalizado, marca_parte_clave)` y `(empresa_id, numero_normalizado)` en alternos.

## Trampas
- Los parámetros de origen de `Utiles.Origen` ocupan `@ahora`, `@u` (usuario) y `@dsp`: no reutilizar `@u` para otra cosa.
- Las rutas de navegación y de unidad usan permisos de CAT y TER; la regla (e) de arquitectura exige que el módulo los declare (ver el reporte de IT-048).
- Pruebas de datos: marcas y números inventados (`Marca de prueba`, `PRB-0001`); los normalizados se escriben a mano.

## Versiones del catálogo (parte 2; DEC-123, DEC-156)
- **Paquete:** ZIP con un CSV por sección (`marcas`, `modelos`, `configuraciones`, `tiposParte`, `partes`, `aplicaciones`, `referenciasCruzadas`), UTF-8, con encabezado; las columnas están en `LectorDePaquete.Secciones`. `sinonimos`, `reglasNormalizacion`, `vinculos` y `numerosAlternos` aún no se admiten (se rechazan como sección desconocida). Límites en `Automotriz:Paquete` (`LimitesDePaquete`): 10 MB comprimido, 30 MB descomprimido, 5,000 filas, celdas de 1,000 caracteres, 20 entradas. El lector de CSV es propio (el de CAT no es compartido).
- **Rango:** cada aplicación y referencia cruzada vive en `version_desde..version_hasta` contra la versión activa de su alcance. Al cargar N: lo nuevo nace con desde=N; lo igual queda tal cual (y conserva la revisión); lo que el paquete ya no trae recibe hasta=N; lo retirado que reaparece se reabre con desde=N; lo manual (`version_desde` NULL) no se toca. Un cambio de contenido (nota, fuente) de una fila ya visible se guarda en la marca y se aplica al activar, y le quita la revisión.
- **Marcas** (`aut_version_marca`): una por fila tocada (`creada`, `cerrada`, `reabierta`, `actualizada`, `sinCambio`) con el valor anterior. Descartar las deshace: lo creado queda `retirada` (sin borrado) y lo cerrado o reabierto vuelve a su estado. Por eso cargar, descartar y cargar otra vez no resucita lo descartado.
- **Estados y reglas:** una carga con errores queda `conErrores` (con sus errores, hasta 1,000 guardados) y no toca datos; sin errores queda `validada`. Una sola versión pendiente (`cargando`, `incompleta` o `validada`) por empresa: la segunda es 409 `aut.version.pendiente`. Activar y descartar solo valen para versiones de la propia empresa; las de plataforma se leen y no se activan desde una empresa. Descartar no admite `activa` ni `reemplazada`.
- **Concurrencia:** cargar, activar y descartar toman el cerrojo `version` de la empresa (`aut_cerrojo`, `FOR UPDATE`): una sola operación a la vez. Activar es una transacción: la activa pasa a `reemplazada`, la validada a `activa` y se aplican los cambios de contenido.
- **Eventos:** solo `aut.version.activada` (uno por versión); cargar y descartar dejan bitácora.
- **Trampa:** `aut.version.pendiente` y `aut.version.en_proceso` son 409 aunque `RespuestasApi` no los reconoce por sufijo: `RutasDeVersiones.Responder` lo corrige. Los números de versión de una descartada se pueden reutilizar.
