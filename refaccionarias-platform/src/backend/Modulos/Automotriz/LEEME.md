# Módulo AUT (catálogo automotriz y compatibilidad)

Contrato: SPEC-AUT-001 §5.1 y sus precisiones (DEC-130), DEC-123, DEC-127, SC-014. IT-048 parte 1 (esta); la parte 2 son las versiones del catálogo y la parte 3, la búsqueda.

## Rutas (`/api/v1/aut`), todas con la empresa de la sesión
| Grupo | Rutas | Permiso |
|---|---|---|
| Navegación | `GET vehiculos/marcas`, `vehiculos/modelos`, `vehiculos/configuraciones`, `tipos-parte`, `partes-referencia` | `cat.producto.consultar` (de CAT) |
| Aplicaciones | `GET aplicaciones` (y `/{id}`), `POST`, `PUT /{id}`, `POST /{id}/revisar` | `aut.compatibilidad.revisar` |
| Referencias | `GET/POST referencias-cruzadas`, `PUT /{id}` | `aut.compatibilidad.revisar` |
| Vínculos y alternos | `GET/POST/PUT vinculos`, `numeros-alternos` | `aut.compatibilidad.revisar` |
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
