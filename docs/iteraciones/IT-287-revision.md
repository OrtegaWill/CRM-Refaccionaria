# IT-287 — Revisión (DEC-170, aislamiento y permisos; cubre la acotada)

- **Fecha:** 2026-12-05. Commits propios `badd1ebb..f85f60c9` (base con IT-286 e IT-268 ya revisadas). Copia de revisión aparte, en `f85f60c9`.
- **Veredicto: PASA.**

## Comprobaciones

1. **Exclusividad — PASA.** 12 archivos, todos en la reserva (tabla N-11 del plan, sus pruebas, SPEC-CORE-002, `catalogo-api.md`, LEEME de Core, Catalogo y Terceros, la ficha).
2. **Otra empresa — PASA.** Descarga (`Archivos.cs:222`) y lista (`Archivos.cs:292-295`) filtran siempre por `empresa_id` de la sesión; 404 en ambos alcances (pruebas 1, 2 y 4). La siembra copia el contenido a la carpeta de la empresa de la sesión: el 404 lo da el filtro, no el disco.
3. **Sucursal solo donde la entidad es de sucursal — PASA.** `Archivos.cs:229` y `:292`. Entidad no declarada: cuenta como de sucursal (falla cerrada).
4. **Alcance contra el modelo de datos — PASA.** `cat_concepto` y `ter_tercero` son nivel E en `05-data-model/catalogo-tablas.md:75` y `:59`; ambos se declaran `Empresa`.
5. **Permisos — PASA.** Sigue siendo el de la entidad vinculada, evaluado con `IPermisos` de la sesión (sucursal de sesión); sin lectura, 403 en descarga y lista (prueba 3); solo cuentan los vínculos visibles.
6. **Subida, vínculo, borrado — PASA.** La subida guarda empresa y sucursal de la sesión (`Archivos.cs:181`), sin cambio; no hay borrado (`TablasDeCore.cs:14-15`, solo Leer|Insertar). `IArchivosGenerados` (exportaciones de REP) filtra por empresa y no tiene vínculo: no sale por `GET /core/archivos/{id}`; sin cambio.
7. **Pruebas — PASA.** Build Release `-warnaserror` 0 errores; integración filtrada (4 clases de archivos) 19/19 contra el MySQL compartido.
8. **Mutaciones propias (3, todas muertas):** `ter_tercero` de sucursal (1 falla); alcance invertido en la lista (3); `||`→`&&` en la visibilidad de la descarga (4). Las 7 del programador no se repitieron.
9. **Alcance y fronteras — PASA.** Sin migración, sin replicación (V1), nada del giro en el núcleo; ningún módulo lee `core_archivo`.

## Observaciones para el coordinador (no bloquean)

- **`IArchivosVinculados` incoherente con N-11:** `ArchivosVinculados.cs:25` y el contrato (`Core.Contratos/ArchivosVinculados.cs:8`) siguen filtrando por sucursal. Hoy no tiene consumidor de producción (solo `ArchivosVinculadosPruebas`) y falla cerrada; antes de que una entidad de empresa lo use, debe tomar el alcance declarado. Fuera de la reserva: a cola.
- **`catalogo-tablas.md:31-32` (`core_archivo`, `core_archivo_vinculo` con nivel S): sí debe corregirse.** Tras DEC-212 la fila no es de sucursal: su visibilidad la fija la entidad, y `sucursal_id` es la sucursal de origen. El nivel guía la sincronización (SPEC-SYN-002, V1); con S, el archivo de un concepto o tercero no llegaría a las demás sucursales. Propuesta: «E (se ve según la entidad, DEC-212; `sucursal_id` = sucursal que lo subió)». Es del expediente y fuera de esta reserva.
- `AlcanceDeArchivos.Empresa` es el valor 0 (`Transversales.cs:84`): un `default` daría el alcance amplio. Hoy no ocurre (la propiedad es obligatoria y la falta de declaración falla cerrada); conviene que el valor 0 sea el restrictivo si el enum se toca.

Limpieza: sin procesos ni contenedores propios.
