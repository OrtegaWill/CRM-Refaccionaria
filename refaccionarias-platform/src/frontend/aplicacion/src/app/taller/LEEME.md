# Taller (TAL) — pantallas de recepción (IT-389, IT-410)

Detrás de la bandera `taller` (**apagada** en `entorno.ts` y `entorno.desarrollo.ts`). Contrato: SPEC-TAL-001 §6.1; servidor
(OC-06 a OC-08) ya está en `main`: IT-410 confrontó el contrato supuesto con el real; las pruebas siguen usando peticiones simuladas.

## Rutas (`/taller`, `SeccionConSubsecciones`)

| Ruta            | Pantalla                                                                                                                    | Permiso                                                          |
| --------------- | --------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| `ordenes`       | `Ordenes`: lista con búsqueda `q`                                                                                           | `tal.orden.consultar` (y «Recibir unidad» con `tal.orden.abrir`) |
| `ordenes/:id`   | `OrdenFicha`: encabezado con `acciones`, pestañas (Recepción y Bitácora con contenido; las otras vacías para OC-23 a OC-27) | `tal.orden.consultar`                                            |
| `recepcion`     | `Recepcion`: asistente de ocho pasos                                                                                        | `tal.orden.abrir`                                                |
| `configuracion` | `Configuracion`: listas de verificación y campos obligatorios                                                               | `tal.asignacion.administrar`                                     |

Con la bandera apagada: sin menú, `/taller/...` sigue pendiente (`rutaPendienteDeTaller`) y no sale ninguna petición a `/tal`.

## Contratos

- Usa: `TallerServicio` (`@nucleo/taller`), `ArchivosServicio` (`/core/archivos`, entidades `tal_orden_ingreso` y `tal_orden_firma_ingreso`), `TercerosServicio` (clientes y unidades), `TerceroFormulario` y `UnidadFormulario` (alta sin salir).
- Contrato confirmado contra el servidor real (IT-410): lista paginada con `puntos` (traen también los inactivos: `activo`), campos siempre los seis, respuestas `si`/`no` y `bien`/`regular`/`mal`, `acciones` de T1 `editarRecepcion`, `aceptar`, `asignar`.

## Trampas

- Borrador en el servidor (no en el equipo): al cambiar de paso y cada 20 s con cambios; abrir lo descarta. Nada del negocio en caches ni almacenamiento del navegador (lo vigila `banderas.prueba.mjs`).
- «Abrir» usa `IntentoLogico`: el mismo cuerpo repite la `Idempotency-Key`; confirmar orden abierta o agregar la nota cambia el cuerpo y por eso la clave. 409 `tal.orden.ya_abierta` = éxito.
- El folio solo se ve después del paso 6. Las fotografías y la firma se suben después de abrir (CORE exige que la orden exista).
- Fotografía: se reduce a 1600 px, se recodifica a JPEG y se quitan los segmentos APP1/APP13 (`imagen.ts`).
- Firma con el dedo: solo con puntero; la vía por teclado es el archivo de la hoja firmada o el motivo.
- Comprobante en pantalla con la marca «DOCUMENTO DE PRUEBA» (D-T5); sin textos legales (N4).
- La lista vigente la decide el servidor (la propia del tipo o la general, activas y de ingreso); la pantalla usa la misma regla y solo los puntos activos (`recepcion-datos.ts`). Sin puntos activos no hay paso ni `listaId`.
- `fechaPrometida` viaja como instante ISO (mediodía local del día escrito); el servidor no acepta «AAAA-MM-DD» suelto.
- Título del borrador: 200 caracteres como máximo.
