# Dudas que bloquean V1-c (BORRADOR)

Surgen de contrastar SPEC-CORE-003 y SPEC-CRM-002 (Aprobadas, DEC-238) con `main` (`ccc2ad1c`). Las
técnicas las decide el coordinador; las de negocio llevan recomendación escrita para Ortega; los valores
sin fuente quedan «pendiente de dato». Las dudas N1-N12, A1-A6 y T1-T4 de `dudas-negocio.md` ya están
resueltas por DEC-238 y no se repiten.

## Técnicas (para el coordinador)

| Id | Pregunta | Bloquea | Recomendación |
|---|---|---|---|
| T-01 | SPEC-CORE-003 §4 dice que `core_aviso` «ya existe en `core/0005`»; no existe (`core/0005` línea 5: «es de E2 y no se crea aquí»; `catalogo-tablas.md`: «planeado») | AV1 | La migración `core/0017` (número al integrar) **crea** las dos tablas. Corrección de texto en §4 y §11 por SC menor; no cambia el diseño. **Resuelta en SC-035**. |
| T-02 | El contrato pide `string? Rol`, pero `core_rol` no tiene código: solo `id` y `nombre` (los semilla tienen `id` fijo, `core/0012` y `core/0016`). Usar el nombre acopla el módulo a un texto que el cliente puede copiar o renombrar | AV1 | `Guid? RolId` en `PublicarAviso` y columna `destino_rol_id` con FK a `core_rol`; el módulo que avisa a un rol semilla usa su `id` fijo publicado en `Core.Contratos`. Enmienda §4-§5 en la misma SC que T-01. **Resuelta en SC-035**. |
| T-03 | §5 pide publicar en la misma transacción del hecho; §8 dice que una falla del aviso no deshace la operación. En una sola transacción no se pueden cumplir las dos | AV1, CR5 | (a) Dentro de una operación de usuario, el aviso se inserta en la transacción ambiente (como `IBitacora`); las validaciones del aviso son errores de programación del módulo y se prueban, no se capturan. (b) Desde una tarea programada (CR5), cada aviso va en su transacción, con `clave_unica` y reintento en la siguiente vuelta; el fallo queda en el resultado de la tarea. Se anota en §8 por SC. **Resuelta en SC-035**. |
| T-04 | La purga la haría «una cuenta de mantenimiento con `Borrar` solo en avisos»; esa cuenta no existe: los privilegios se declaran por módulo (`TablasDe*.cs`) | AV2 | `Borrar` en `core_aviso` y `core_aviso_lectura` dentro de la cuenta de CORE, usado solo por `PurgarAvisos`; prueba de arquitectura que busca `DELETE FROM core_aviso` y solo lo admite en ese archivo. **Resuelta en SC-035**. |
| T-05 | Alta de prospecto: `ITerceros` no da de alta terceros ni agrega roles, y la detección de duplicado (BR-TER-001) es de TER | TR1, CR2 | `IRolesDeTercero` con `RegistrarProspectoAsync(empresa, datosMinimos)` → `Registrado(id)` o `Duplicado(id)`; `AgregarRolAsync(empresa, tercero, rol)` idempotente; `RolesAsync`. Corre en la transacción ambiente del que llama; la bitácora del alta es de TER. **Resuelta en SC-035**. |
| T-06 | Compras para segmentos e indicadores: ¿ampliar `IDocumentosPorSeguir` o puerto hermano? ¿Qué es «compra»? | VS1, CR3, CR4 | Puerto hermano `IComprasDeTerceros` en `Terceros.Contratos`, implementado por VEN (CRM solo → TER). «Compra» = documento de venta **confirmado y no cancelado**, por su fecha de confirmación en el día local de la sucursal; una devolución no la borra (N12: «sin venta confirmada en N días»). **Resuelta en SC-035**. |
| T-07 | Las etapas las administra «el Administrador de empresa» sin permiso nuevo, pero el código autoriza por permiso, no por rol | CR1 | Declarar `crm.etapa.administrar` solo con rol semilla Administrador de empresa (mismo efecto que pide la spec) y su fila en `permisos.md` §3.4; enmienda de §9 en la SC de T-01. **Resuelta en SC-035**. |
| T-08 | Tareas por eventos del taller (§6.8, §6.9): no existe la entrega de eventos a módulos de la sucursal (SYN-002 T4) ni se declaran `tal.orden.rechazada`, `tal.recomendacion.registrada`, `tal.orden.entregada`, `tal.servicio.proximo_vencer` | CR6 | Fuera de la ola, como dice la spec. T4 (cursor por módulo sobre la bandeja) no está en SYN-01 a SYN-09: el coordinador decide si agrega una iteración al carril S o la deja para después de E2. **Resuelta en SC-035**. |
| T-09 | Visibilidad: «vendedor lo suyo» = ¿`responsable_id` o quien creó? | CR1-CR4 | `responsable_id` = usuario de la sesión, salvo quien tenga `crm.actividad.consultar_todas` (sucursal). Prospectos: los que tienen una oportunidad o tarea a cargo del usuario, o que él registró. **Resuelta en SC-035**. |
| T-10 | Motivos de pérdida: la spec menciona «la de `core_motivo` semilla» | CR1 | Sin migración de CORE: el tipo `crm.oportunidad.perdida` se declara con `IDeclaraTiposDeMotivo` (como `TiposDeMotivoDeInventarios.cs`); los motivos los captura el cliente («pendiente de dato»). **Resuelta en SC-035**. |

## De negocio (recomendación para Ortega)

| Id | Pregunta | Bloquea | Recomendación |
|---|---|---|---|
| N-01 | El asesor de servicio ve «solo lo que nace del taller», pero sin CR6 nada nace del taller y no hay marca de origen | CR1 (visibilidad) | En V1-c el asesor ve lo que tiene a cargo, como el vendedor; «lo del taller» se agrega con CR6 (columna de origen opaca). No retrasa la ola. **Resuelta en SC-035** (DEC-243 punto 6). |
| N-02 | Pendientes de revisión que anotó el coordinador (CHECKPOINT 6-dic): aviso crítico fuera de «leer todos» y monto ponderado del embudo | Nada (la spec ya los fija) | Mantener lo aprobado (DEC-238); si Ortega cambia algo, entra por SC antes de PA1 y CR3. **Resuelta en SC-035** (DEC-243 puntos 4 y 5: se mantiene). |

## Pendiente de dato (sin valor inventado; no bloquea programar)

Lista de orígenes del prospecto; etapas del embudo y su `probabilidad_base`; motivos de pérdida; días que
se conservan los avisos leídos (sin valor, AV2 solo purga los caducados); plazo de conservación de datos
de prospectos. Las pruebas crean sus propios valores ficticios.

## Qué bloquea cada iteración

AV1: T-01, T-02, T-03 · AV2: T-04 · TR1: T-05 · VS1: T-06 y TR1 integrada · CR1: T-07, T-09, T-10, N-01 ·
CR2: TR1 · CR3, CR4: VS1 · CR5: AV1 y T-03 · CR6: T-08.

## SC pendiente: avisos dirigidos a un rol semilla (hallazgo de la revisión de IT-418, 2026-12-07)
La spec (SPEC-CORE-003 §5, T-02) manda usar el id fijo del rol semilla, pero los usuarios solo tienen copias con otro id (DEC-080) y `core_rol` no guarda de qué semilla salió cada copia: un aviso a un rol semilla se guarda y nadie lo ve. Recomendación de la revisión: SC que agregue `rol_origen_id` a `core_rol` (lo llena CopiarRol, también desde PrimeraConfiguracion) y que el filtro acepte el rol asignado o su origen; rechazar con 422 no basta. **Bloquea a CR5** (primer módulo que avisa a un rol), no a AV1. Menor: AvisosPublicacion.cs:113 comprueba que el rol exista sin filtrar por empresa. Decide el coordinador por delegación (cambio de contrato de CORE: pasa por SC).
