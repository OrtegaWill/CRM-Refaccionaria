# Plan de N-04 y N-11 (DEC-212)

- **Estado:** plan de IT-249. No autoriza programar: cada parte abre su ficha con plan aprobado (DEC-032).
- `BE/` es `refaccionarias-platform/src/backend/`; `INT/` es `BE/Pruebas/Integracion/`; `FE/` es `refaccionarias-platform/src/frontend/`.

## N-04. Aviso de vencimiento del certificado del servidor (opción B)

**Decidido (DEC-212):** procedimiento escrito y aviso visible antes del vencimiento; sin tarea programada de renovación.

**Lo que ya existe.** El procedimiento está escrito: `refaccionarias-platform/instalador/LEEME.md`, «Vigencia y renovación del certificado del servidor» (730 días; el instalador renueva solo si se vuelve a correr y faltan menos de 30 días, ya venció o cambió la dirección). La parte A queda cubierta; si IT-245 cambia ese LEEME, conserva la sección.

**Diseño corto del aviso.**
1. **Dónde se ve:** en el indicador del respaldo que ya muestra el cascarón (`FE/aplicacion/src/app/cascaron/indicador-respaldo*`), con el mismo permiso `core.respaldo.consultar` y la misma ruta `GET /core/respaldos/estado`. Es el lugar donde E1 ya pone los avisos del administrador (SPEC-CORE-002 §8, CP-CORE-56), sin bandeja de avisos (V1).
2. **Qué se agrega al contrato:** un campo `certificado`, nulo cuando el servidor no usa certificado propio (desarrollo): `{ venceEn, diasRestantes, semaforo: "verde"|"amarillo"|"rojo" }`. Rojo si ya venció; amarillo si faltan 30 días o menos; verde en otro caso. Lo calcula el servidor; la pantalla no recalcula.
3. **Por qué 30 días:** es la ventana en la que volver a correr el instalador sí renueva. Avisar antes llevaría a una corrida que no cambia nada. Si el dueño prefiere otra cifra, la fija él; no se inventa otra.
4. **Texto en pantalla:** «El certificado del servidor vence el {fecha}. Vuelva a correr el instalador con los datos de siempre (LEEME del instalador, “Vigencia y renovación”).». Vencido: «El certificado del servidor venció el {fecha}. …» con el mismo remedio.
5. **De dónde sale la fecha:** el anfitrión ya abre el certificado al arrancar (`BE/Anfitrion.Sucursal/Web/ServidorWeb.cs`, por archivo PFX o por huella). Expone su fecha de vencimiento por una interfaz pequeña que CORE consume (nombre de trabajo `IVigenciaDelCertificado`, en `BE/Compartido/`); CORE no lee archivos del anfitrión. Sin certificado configurado devuelve nulo.
6. **Sin tabla, sin migración, sin evento, sin tarea programada.**

**Enmienda propuesta** (SPEC-CORE-002 §5.1, renglón de `GET /core/respaldos/estado`; se escribe en la iteración que lo programa): agregar el campo `certificado` con la regla del punto 2 y la cita «DEC-212, N-04».

**Iteración sugerida:** compleja (seguridad; contrato de CORE y anfitrión). Una sola, servidor y pantalla juntos, o dos encadenadas si el coordinador lo prefiere.

| Crear | Modificar |
|---|---|
| Interfaz y su implementación en el anfitrión; `INT/Core/VigenciaDelCertificadoPruebas.cs` | `BE/Modulos/Core/Core.Aplicacion/Transversales/Respaldo.cs` (`EstadoDeRespaldoDto` y `ConsultarEstadoDeRespaldo`); `BE/Anfitrion.Sucursal/Web/ServidorWeb.cs` o el registro de servicios del anfitrión; `FE/aplicacion/src/app/cascaron/indicador-respaldo*` y su servicio en `FE/bibliotecas/nucleo/control/control.servicio.ts`; SPEC-CORE-002 |

Espera a que no haya otra iteración abierta en `Anfitrion.Sucursal/` (C2-a lo usa) ni en `Modulos/Core`.

**Pruebas:** con un reloj fijo, certificado a 31, 30 y 0 días y vencido: verde, amarillo, amarillo y rojo; sin certificado: `certificado` nulo; sin `core.respaldo.consultar`: 403 como hoy. Pantalla: el texto aparece en amarillo y rojo y no en verde.

**Mutaciones que deben morir:** el umbral en 31 o 29; vencido en amarillo; el campo visible sin el permiso.

## N-11. Archivo de una entidad de empresa (opción A)

**Decidido (DEC-212):** el archivo es de la entidad y se ve en toda la empresa; se programa antes de la segunda sucursal (V1). En una sola sucursal no hay efecto.

**Cómo está hoy:** `BE/Modulos/Core/Core.Aplicacion/Transversales/Archivos.cs` guarda `empresa_id` y `sucursal_id` de la sesión y filtra la descarga y la lista por las dos. Las entidades que admiten archivos las declara cada módulo con `IEntidadConArchivos` (`BE/Modulos/Core/Core.Contratos/Transversales.cs`): hoy, conceptos de CAT (`ArchivosDeConceptos`) y terceros de TER (`ArchivosDeTerceros`).

**Texto de enmienda** (SPEC-CORE-002, «Archivos», después de la descripción de `GET /core/archivos/{id}`; se escribe en la iteración que lo programa):

> - Un archivo pertenece a la entidad a la que se vincula (DEC-212, N-11). Si la entidad es de empresa, el archivo se ve y se descarga desde cualquier sucursal de la empresa; si es de sucursal, solo desde la suya. El alcance lo declara el módulo dueño de la entidad. Se conserva la sucursal que lo subió. El permiso sigue siendo el de la entidad vinculada y nunca se ve un archivo de otra empresa (BR-CORE-001).

**Mecanismo propuesto (técnico, para la ficha):** `IEntidadConArchivos` declara el alcance de su entidad (empresa o sucursal); `Archivos.cs` filtra por sucursal solo si el alcance es de sucursal. La ficha confirma con el modelo de datos el alcance de conceptos y terceros antes de declararlo; no se supone. Sin migración: `core_archivo.sucursal_id` ya existe y se sigue llenando.

**Dependencia:** que el archivo llegue a las otras sucursales es de la sincronización (SPEC-SYN-002, V1). Este cambio solo decide quién lo ve donde ya está; la ficha lo deja escrito y no programa replicación.

**Reserva para cuando toque** (compleja: aislamiento y contrato entre módulos):

| Crear | Modificar |
|---|---|
| `INT/Core/ArchivosDeEntidadPruebas.cs` | `BE/Modulos/Core/Core.Contratos/Transversales.cs` (`IEntidadConArchivos`); `BE/Modulos/Core/Core.Aplicacion/Transversales/Archivos.cs`; `BE/Modulos/Catalogo/Catalogo.Aplicacion/ArchivosDeConceptos.cs`; `BE/Modulos/Terceros/Terceros.Aplicacion/ArchivosDeTerceros.cs`; `INT/Transversales/ModuloTransversalesPrueba.cs` (entidad de prueba); SPEC-CORE-002 |

Espera: `Modulos/Core`, `Modulos/Catalogo` (IT-248) y `Modulos/Terceros` libres; antes de abrir V1 con la segunda sucursal.

**Pruebas:** dos sucursales de la misma empresa: archivo de entidad de empresa visible en ambas; de entidad de sucursal, solo en la suya; otra empresa, 404 en los dos casos; sin el permiso de la entidad, negado.

**Mutaciones que deben morir:** quitar el filtro de empresa; quitar el filtro de sucursal también para entidades de sucursal; ignorar el alcance declarado.
