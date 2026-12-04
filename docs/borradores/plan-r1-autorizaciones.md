# Plan técnico R1: la bandeja aprueba y Inventarios rechaza al consumir

- **Origen:** reporte de IT-142; AUDITORIA-seguimiento-2026-12-04, R1. **Ficha:** IT-197 (solo documento). Guardar en `docs/borradores/plan-r1-autorizaciones.md`.
- **Fuentes:** BR-CORE-011; SPEC-CORE-002 §5.1 y §7 (Aprobada, DEC-060); SPEC-INV-002 §5.1 «428 por límite» y §7 (Aprobada, DEC-127).
- **Rutas:** `B` = `refaccionarias-platform/src/backend/`, `Mig` = `refaccionarias-platform/database/migrations/`.

## 1. Causa, verificada en el código

Hay dos personas distintas:

- **Quien pide en CORE.** Es la sesión que recibió el 428. `SolicitarAsync` guarda `solicitante_id = @u` (`B/Modulos/Core/Core.Aplicacion/Transversales/Autorizaciones.cs:280-283`).
- **La parte interesada para INV.** En un ajuste es quien lo solicitó (`ajuste.SolicitadoPor`). En un conteo son quienes contaron.

La bandeja solo compara al autorizador con quien pidió en CORE (`Autorizaciones.cs:451-463`, comparación en `:454`). INV, en cambio, revisa a la parte interesada después de consumir la autorización:

- **Ajuste:** `B/Modulos/Inventarios/Inventarios.Aplicacion/Ajustes.cs:350-358`. Si quien aprobó es `SolicitadoPor` y el parámetro está apagado, responde 422 `inv.ajuste.autoautorizacion_no_permitida`.
- **Conteo:** `B/Modulos/Inventarios/Inventarios.Aplicacion/Conteos.cs:677-681`. Si quien aprobó es un contador, responde 422 `inv.conteo.autorizacion_del_contador`, sin importar el parámetro.

Escenario: A pide la merma; B, con límite corto, la autoriza y recibe el 428; A la aprueba en la bandeja y CORE responde 200. B reenvía e INV responde 422. Se revierte el consumo y la autorización queda «aprobada» sin uso hasta que vence. Las pruebas actuales fijan ese comportamiento como esperado: `B/Pruebas/Integracion/Inventarios/AutorizacionDeConteosYAjustesPruebas.cs:49-56` (`PedirYAprobarAsync` exige 200) y `:60-89`.

**Segundo síntoma.** Con el parámetro encendido (`:92-106`), `inv_ajuste.autoautorizada` vale 1 pero `core_autorizacion.autoautorizada` vale 0. El reporte de autoautorizaciones de CORE (SPEC-CORE-002 §9) no ve ese caso.

## 2. Contrato (CORE no lee tablas de INV y no se agregan dependencias)

INV declara, al pedir, a quién excluye. CORE lo guarda con la solicitud y lo hace cumplir al resolver. No se usa una llamada de vuelta de CORE a INV, porque sería una dependencia inversa y los datos podrían cambiar entre la petición y la resolución. En `B/Modulos/Core/Core.Contratos/Autorizaciones.cs`:

```csharp
/// Persona que el módulo excluye de aprobar esta solicitud (BR-CORE-011). SalvoAutoautorizacion: la admite el parámetro
/// core.autorizacion.autoautorizacion_permitida (queda marcada); si es false, no la aprueba nunca.
public sealed record ExclusionDeAutorizador(Guid UsuarioId, bool SalvoAutoautorizacion);
// PeticionDeAutorizacion: nuevo último parámetro opcional, sin romper a los ~15 llamadores posicionales.
//   IReadOnlyList<ExclusionDeAutorizador>? Excluidos = null
```

- **Alta de la solicitud.** Se guarda en la columna nueva `excluidos JSON NULL` al insertar.
  - Se deduplica y se aceptan hasta 100 personas. `Guid.Empty` o más de 100 lanzan `ArgumentException`, porque es un error de programación.
  - No entra en `clave_pendiente`. El documento ya es la huella de las líneas, así que la misma huella lleva los mismos excluidos.
  - No viaja en el 428, ni en `AutorizacionDto`, ni en el evento `core.autorizacion.resuelta`. La API no cambia.
- **Aprobar en `ResolverAsync`,** después de la regla actual del solicitante:
  - Autorizador excluido con `SalvoAutoautorizacion = true`: se aplica la misma regla del parámetro y se marca `autoautorizada = 1`.
  - Autorizador excluido con `false`: 422.
  - En los dos casos se reutiliza `core.autorizacion.autoautorizacion_no_permitida`. No hay código nuevo, el mensaje del front (`administracion.errores.ts:89`) sirve igual y no se tocan pantallas.
- **Rechazar:** sin cambio. Hoy el solicitante también puede rechazar su propia solicitud.
- **Lista `GET /core/autorizaciones`:** `PuedeResolver` también oculta la solicitud al excluido que no podría aprobarla. Así cumple SPEC-CORE-002 §5.1: «lista solo las que el usuario puede resolver». `ObtenerAsync` no cambia.
- **Llamadas desde INV:**
  - `Ajustes.cs:338-340` agrega `Excluidos: [new(ajuste.SolicitadoPor, true)]`.
  - `Conteos.cs:665-667` agrega los contadores de **todas** las líneas, como en `:633` y `:678`, cada uno con `false`.
  - Las comprobaciones posteriores de INV (`Ajustes.cs:350-358`, `Conteos.cs:677-681`) se quedan como respaldo para las solicitudes anteriores a la migración, que tienen `excluidos` en NULL.

## 3. ¿Exige decisión de negocio?

No. Las reglas ya están decididas: BR-CORE-011 (CONFIRMADO, DEC-204); SPEC-INV-002 §5.1 («si el autorizador es quien solicitó o quien contó: 422») y §7.

Sí hace falta una decisión técnica del coordinador (DEC-071, tipo A) para registrar una enmienda de redacción a SPEC-CORE-002:

- **§5.1, error 422 `autoautorizacion_no_permitida`:** «si es el solicitante o una persona que el módulo excluyó al pedir, y el parámetro no lo permite; o si el módulo la excluyó sin admitir el parámetro».
- **§7:** el mismo texto.
- **§4:** la columna `excluidos`.

`catalogo-api.md` no cambia.

## 4. Archivos a reservar (un solo programador de servidor; clasificación compleja)

- `B/Modulos/Core/Core.Contratos/Autorizaciones.cs`
- `B/Modulos/Core/Core.Aplicacion/Transversales/Autorizaciones.cs` (inserción, resolución y lista)
- `Mig/core/0015_autorizacion_excluidos.sql` (nuevo): `ALTER TABLE core_autorizacion ADD COLUMN excluidos JSON NULL AFTER reservada;`
- `B/Modulos/Inventarios/Inventarios.Aplicacion/Ajustes.cs` y `Conteos.cs` (solo la construcción de la petición)
- `B/Pruebas/Integracion/Inventarios/AutorizacionDeConteosYAjustesPruebas.cs`, y uno nuevo: `B/Pruebas/Integracion/Transversales/ExcluidosDeLaBandejaPruebas.cs`
- `B/Pruebas/Integracion/Transversales/EsquemaCore002Pruebas.cs`, solo si comprueba las columnas (verificarlo al empezar)
- SPEC-CORE-002 (§4, §5.1, §7): la enmienda la escribe el coordinador. IT-188 ya está en main.

Choques: ninguno con las reservas abiertas en `docs/estado.md` (IT-192 pantallas, IT-195 Finanzas, IT-196 instalador).

## 5. Pruebas (integración con Docker)

1. **Ajuste, parámetro apagado.** A pide, B recibe el 428 y A aprueba en la bandeja: 422 `core.autorizacion.autoautorizacion_no_permitida`. La solicitud sigue `pendiente`, la existencia no cambia y el ajuste sigue `solicitado`. Reemplaza la prueba de `:77-89`.
2. **Ajuste, parámetro encendido.** A aprueba: 200, `core_autorizacion.autoautorizada = 1`; B reenvía: 200 y `inv_ajuste.autoautorizada = 1`. Amplía la de `:92-106`.
3. **Conteo, parámetro encendido.** El contador aprueba en la bandeja: 422. El parámetro no lo salva. Reemplaza la de `:60-74`.
4. **Conteo con `lineaIds`.** Si el contador capturó una línea que no se autoriza, igual recibe 422.
5. **Un tercero C con límite aprueba:** 200, y el reenvío de B aplica el ajuste. Es el camino feliz, sin regresión.
6. **Respaldo de INV.** Se pone `excluidos = NULL` por SQL antes de que A apruebe: CORE responde 200 e INV vuelve a responder su 422.
7. **Lista.** A, con el permiso y el parámetro apagado, no ve la solicitud en `?estado=pendiente`; C sí la ve.
8. **Regresión.** Correr completas `Transversales/AutorizacionesPruebas.cs` (`:135`), `Inventarios/AjustesPruebas.cs` y las pruebas de Ventas, Caja, Compras y Finanzas que llaman a `ExigirAsync`, que no cambian. También arquitectura (fronteras y tablas declaradas) y `dotnet format`.

## 6. Mutaciones que deben morir

| Mutación | La mata |
|---|---|
| Quitar la comprobación de excluidos en `ResolverAsync` | 1, 3 |
| Tratar a todo excluido como absoluto (ignorar `SalvoAutoautorizacion`) | 2 |
| Tratar a todo excluido como sujeto al parámetro | 3 |
| No marcar `autoautorizada` al excluido que admite el parámetro | 2 |
| Omitir `excluidos` en el INSERT | 1, 3 |
| Ajustes no pasa `Excluidos` | 1 |
| Conteos pasa solo los contadores de las líneas elegidas | 4 |
| Quitar el filtro en `PuedeResolver` | 7 |
| Borrar el respaldo de INV (`Ajustes.cs:351`) | 6 |

## 7. Tamaño y revisión

- **Tamaño M.** Contrato de unas 15 líneas, CORE unas 50, migración 3, INV 2 por archivo, pruebas entre 150 y 200.
- **Clasificación:** compleja, porque toca autorizaciones e inventario. Segunda revisión con Opus (DEC-170).
- **Secuencia:** primero la enmienda de la especificación (coordinador), luego contrato y migración, CORE, INV y pruebas. Todo en un solo PR.

### Critical Files for Implementation
- refaccionarias-platform/src/backend/Modulos/Core/Core.Contratos/Autorizaciones.cs
- refaccionarias-platform/src/backend/Modulos/Core/Core.Aplicacion/Transversales/Autorizaciones.cs
- refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Aplicacion/Ajustes.cs
- refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Aplicacion/Conteos.cs
- refaccionarias-platform/src/backend/Pruebas/Integracion/Inventarios/AutorizacionDeConteosYAjustesPruebas.cs
