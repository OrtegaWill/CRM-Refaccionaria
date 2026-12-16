# Enmienda propuesta: política de precios en el portal, borrador y publicación (DEC-282)

**Incorporada a las especificaciones el 2026-12-15** (SPEC-SYN-001, SPEC-SYN-002, SPEC-SYN-003, SPEC-CAT-002 y `permisos.md`).

Estado: PROPUESTA del planificador; resoluciones N1/N3/§7.3 aceptadas por el coordinador en DEC-284 (revocables por Ortega). Pasa a las especificaciones con la ficha F0. Fichas F1–F6 más abajo (§3); F1 usa un archivo nuevo bajo Core.Contratos (autorizado por el coordinador).

Informe de solo lectura para DEC-282 sobre `main` (10dbbed72). No compilé, no corrí pruebas y no escribí archivos.

**Lo que encontré en el código y cambia el planteamiento**
- `PublicarVersion` (`Sincronizacion.Aplicacion/VersionesEnElCentral.cs:131`) ya publica. Exporta cada `ISeccionDeVersion` desde las **tablas vivas del central**, numera con `syn_version_contador … FOR UPDATE`, firma el índice y guarda todo con su bitácora en una sola transacción. `RestaurarAsync` ya existe. Lo que falta:
- las rutas del portal;
- la huella;
- las diferencias;
- la idempotencia;
- el segundo factor.
- **No existe un borrador como tabla.** El «borrador» ya es el estado de las tablas de la empresa en el central. El pendiente del 15-dic («la publicación no la encontré») está atrasado: falta la ruta, no el caso de uso.
- La política ya viaja en la versión: la lista `politicas` de `CapturaDeCatalogo.Tablas` (l.98, IT-607), dentro del ámbito `empresa`. `cat_precio_sucursal` es de la sucursal (DV2-10). Solo va en la línea base y sube por `cat.precio_sucursal.cambiado` (`AplicadorDePrecioDeSucursal.cs`).
- `AdministrarPoliticasDePrecioSucursal` (`PreciosDeSucursal.cs:79`) pide `SesionActual`, que exige sucursal y PC. `Utiles.Origen` (`Comun.cs:77`) ya pone `dispositivo_id` nulo cuando falta, y `cat/0006` lo admite nulo. La ruta PUT de la sucursal lleva `.EscrituraDelCentral()`: con enlace responde 409.
- `SesionDePortal` está en `Core.Contratos/Portal.cs:10`. `SesionDelPortal(Org, Empresa, Usuario)` es de SYN. CAT ya traduce la sesión del portal a la suya propia con `SesionDeRevision(EmpresaId, UsuarioId)` (`RevisionDeAltasUrgentes.cs:13`). La marca `ConfirmacionRecienteDelPortal` pide repetir el segundo factor.
- **En la sucursal**, el latido devuelve solo el número más alto de cada ámbito (`VersionesDelLatido`). `BajarVersiones` (`VersionesEnLaSucursal.cs`) baja, valida y activa sola. El estado ya admite «validada sin activar» para el modo adoptar. El CHECK de `syn_version_recibida.estado` es `VARCHAR(12)` con 4 valores (`syn/0015`). `syn_version_sucursal` solo admite `activa` y `rechazada`.

## (1) Enmienda propuesta (SPEC-SYN-003 §5, §6, §7.3, §8.8; SPEC-SYN-002 §6, §8.5; SPEC-CAT-002 encabezado, §5, §11)

**E1. Entrega.** SPEC-CAT-002 pasa de «Entrega V2» a **V1** (DEC-282). En SPEC-SYN-003, la N2 («precios por sucursal están en V2») se sustituye por: «la política por sucursal entra en V1; el precio de sucursal lo sigue poniendo el gerente en su sucursal (DV2-10)».

**E2. Dónde vive el borrador.** El borrador de un ámbito son las filas de la empresa en las tablas del central (las mismas de la sucursal, ADR-002). Editar el borrador es escribir esas tablas con las reglas de cada módulo. No se crea una tabla de borrador. Mientras haya enlace, la sucursal no las escribe (409 `syn.dato.lo_administra_el_central`), salvo el alta urgente (SPEC-CAT-003).

**E3. huellaDelBorrador.** Es el SHA-256, en hexadecimal, de la cadena `ambito` + `\n` + por cada bloque, en el orden de registro de las secciones, `ambitoDelBloque:resumenHexDelContenido\n`. Los bloques son los que produce `ExportarAsync` en ese momento, que ya es JSON canónico: mismos datos, mismos bytes. **No** lleva número, autor ni fecha. Por eso dos personas que miran el mismo borrador ven la misma huella. Se guarda en la columna nueva `syn_version_publicada.huella_borrador BINARY(32)`, nula en las versiones viejas.

**E4. `GET /versiones/borrador/diferencias?ambito&empresaId`.** Permiso `syn.version.publicar` con alcance de empresa. Responde:
```
{ ambito, huellaDelBorrador, base: { numero|null, publicadaEn },
secciones: [ { seccion, resumen: { altas, cambios, bajas } } ],
cat: { conceptosNuevos[], conceptosDesactivados[], precios: [ { conceptoId, listaPrecioId, anterior, nuevo, variacionPct, vigenteDesde } ],
       politicas: [ { listaPrecioId, categoriaId, antes:{min,max,activa}, despues:{…}, vigenteDesde } ],
       proporcionDePreciosQueCambian },
faltantes: [ DetalleError ] }   // los de 422 syn.version.no_publicable, para corregir antes
```
- La base de comparación es la **última versión publicada** del ámbito, leída de `syn_version_publicada_parte`.
- La comparación con detalle la hace la sección que la sabe hacer, con un contrato nuevo y opcional: `IDiferenciasDeSeccion { Ambito, CompararAsync(BloqueDeVersion? publicado, BloqueDeVersion borrador) }`. CAT lo implementa. Las secciones que no lo implementan (CORE) se comparan con un respaldo genérico de SYN: altas, cambios y bajas por `id` en cada lista.
- Los precios se paginan con tope y sin costo cuando falta `cat.costo.consultar`.

**E5. Publicar: `POST /versiones { ambito, nota, huellaDelBorrador }`.**
- **Permiso:** `syn.version.publicar` con alcance de empresa. **Segundo factor repetido** (`ConfirmacionRecienteDelPortal`, §8.3).
- **Atomicidad:** en la misma transacción de `PublicarVersion` se exporta, se calcula la huella sobre esa misma lectura y se compara. Si difiere, responde 409 `syn.version.borrador_cambio` y no consume número. Si hay faltantes, 422. Se firma y se guarda en una sola transacción, como hoy.
- **Idempotencia:** si la huella pedida es igual a la `huella_borrador` de la **última** publicada del ámbito, responde 200 con esa versión y no crea número. Además lleva la clave de idempotencia del canal (ADR-011), si el canal del portal la admite (no verificado).
- **Restaurar:** `POST /versiones/{n}/restaurar { nota }` pide el mismo permiso y el mismo segundo factor. No cambia el borrador. Las diferencias siguientes muestran el cambio que se deshizo, para que nadie lo vuelva a publicar sin verlo.
- **Otras rutas:** `GET /versiones?ambito` y `GET /versiones/{n}/sucursales` (activa, en espera o rechazada con motivo, y fecha) piden `syn.version.publicar` o `syn.estado.consultar`.

**E6. Cómo llega a la sucursal (sin cambio de mecanismo).** El latido devuelve `versionesDisponibles`, que trae solo el número más alto. Como cada versión es completa, saltarse las intermedias es correcto. Después vienen la descarga reanudable, la firma, la validación y la activación en una sola transacción (SPEC-SYN-002 §8.5).
- La política y los precios llegan **en el mismo bloque de CAT**: un precio nunca llega sin su política.
- Las vigencias futuras (`vigente_desde`) se estrenan a su hora aunque no haya internet.
- Al activarse, los precios de sucursal que quedan fuera del nuevo rango dejan de aplicarse y se listan (DV2-12). No se borran.

**E7. Aplicar o diferir en la sucursal (N3, §8.8).**
- Después de validar, la sucursal calcula **por su cuenta** la proporción de precios de empresa vigentes (concepto × lista) cuyo importe cambia frente a su versión activa. No confía en ningún dato que mande el central.
- Si la proporción pasa el parámetro **de la sucursal** `syn.version.confirmar_si_cambian_pct`, la versión queda en el estado nuevo `en_espera` (cabe en `VARCHAR(12)`; `por_confirmar` no cabe). Se sigue vendiendo con la versión anterior y el latido la informa en un campo opcional nuevo, `enEspera`, sin subir la versión del contrato.
- El portal la muestra como «esperando confirmación en la sucursal».
- La sucursal la confirma o la rechaza con las rutas locales `POST /api/v1/syn/versiones/{ambito}/{numero}/confirmar` y `…/rechazar { motivo }`, con el permiso local nuevo `syn.version.confirmar`.
- Si llega una versión más nueva, reemplaza a la que espera y se vuelve a evaluar contra la **activa**: la comparación es siempre acumulada.
- El parámetro es dato de la sucursal (§5, «parámetros de sucursal») y **no viaja en la versión**. Si viajara, un intruso en el central podría subirlo en la misma publicación.

**E8. Casos de CAT con la sesión del portal.** La ruta del portal resuelve `empresaId` con `IPermisosDelPortal.EnEmpresaAsync(sesion, empresaId, cat.precio.administrar)`. Lo ajeno responde 404 `core.no_existe` y lo visible sin el permiso, 403. Después la traduce a un registro propio de CAT, `SesionDeOficina(EmpresaId, UsuarioId)`, como se hizo con `SesionDeRevision`. Los casos de CAT reciben sobrecargas que usan esa sesión, con dispositivo y sucursal nulos en el origen y la bitácora con `empresaId`. `SesionActual` no se vuelve opcional (§5).
- Rutas: `GET`, `PUT /portal/cat/politicas-precio-sucursal?empresaId` (con `version` por registro, 409) y `GET /portal/cat/precios-sucursal?empresaId&sucursalId[&fueraDePolitica]`. La segunda es **solo lectura** de lo que el central conoce por eventos, con su fecha. El portal **no escribe** precios de sucursal en V1 (DV2-10).

**E9. Alcance.** La organización sale de la sesión. La empresa es un filtro que se cruza con el alcance. Las versiones y el contador son por empresa y ámbito. Toda consulta SQL filtra por empresa (§8.5). Cada ruta nueva lleva su prueba con dos organizaciones.

## (2) Resoluciones recomendadas (por delegación DEC-265, revisables)

- **N1:** entran al portal el dueño o administrador de la organización, el administrador de empresa, Dirección (solo consulta) y el gerente de sucursal (consulta, como en §4). **Editan la política** quienes tienen `cat.precio.administrar` con alcance de empresa; **publican** quienes tienen `syn.version.publicar`. Hoy ambos son solo del Administrador de empresa (DEC-241 D-01). El gerente sigue poniendo el precio de su sucursal en el mostrador.
- Razón: reusa los roles y permisos que ya existen (DEC-241), y el dato de la sucursal sigue siendo suyo (DV2-10).
- **N3:** sí hay confirmación en la sucursal. Se mide como **proporción de precios que cambian**, con el parámetro de sucursal `syn.version.confirmar_si_cambian_pct`. Recomiendo que nazca **sin valor**, y que sin valor se aplique como hoy (sin pedir confirmación), con un aviso en la pantalla de estado de la sucursal: «umbral sin capturar». Para las pruebas se usa un valor marcado «de prueba», igual que el mínimo de 12 de §8.1.
- Razón: el porcentaje es dato del negocio; dejarlo vacío no inventa nada, y un valor por omisión que pida confirmar siempre detendría todas las publicaciones.
- **§7.3:** en CAT no existe hoy un «límite del rol» para los precios; el único caso fuera de límite es el precio **bajo el costo** (428 `cat.precio.autorizar`, DEC-116). En el portal lo autoriza quien tiene `cat.precio.autorizar` con alcance de empresa, con motivo y segundo factor repetido. **Puede ser la misma persona** si tiene el permiso. La publicación da 422 mientras haya una autorización pendiente. Además hay que corregir el texto de §7.3: «de otra persona» pasa a «registrada (BR-CORE-004)».
- Razón: BR-CORE-004 exige registrar quién y por qué, no que sean dos personas, y un negocio con un solo dueño no se quedaría bloqueado.
- Para la política, el límite no aplica al publicarla: lo valida la sucursal cuando el gerente registra su precio (422, y 428 si queda bajo el costo).
- **Encabezado «Aprobada» contra la tabla «Pendiente»:** llenar la tabla §16 de SYN-002 y la §13 de SYN-003 con «Dueño del producto (Ortega) | 2026-12-02 | Aprobada, DEC-140», más un renglón «2026-12-15 | Enmienda DEC-282 (por delegación DEC-265)».
- Razón: DEC-140 es la aprobación vigente; la tabla está atrasada, como ya anotó `cola-de-trabajo.md:139`.

## (3) Fichas (servidor primero; los archivos reservados no se cruzan con 516 a 519, IT-686 ni IT-687)

**F0 · Enmienda de documentos** (simple). `SPEC-SYN-003`, `SPEC-SYN-002` (§6, §8.5, §16), `SPEC-CAT-002`, `docs/02-requirements/permisos.md` (`syn.version.confirmar`) y `registro-decisiones.md`. Lo de `catalogo-api.md` espera a que se fusione 517 y que termine IT-687.

**F1 · Lectura: huella y diferencias** (compleja, aislamiento).
- Nuevos:
- `Sincronizacion.Aplicacion/BorradorDeVersion.cs` (huella, respaldo genérico, listados de versiones y sucursales);
- `Sincronizacion.Api/RutasDeVersionesDelPortal.cs` (solo los GET);
- `Core.Contratos/DiferenciasDeVersion.cs` (`IDiferenciasDeSeccion`). Es un archivo nuevo, no lo toca 516, pero está bajo `Core/**`: necesita la autorización del coordinador;
- `Catalogo.Aplicacion/Sincronizacion/DiferenciasDeCatalogo.cs`;
- `Pruebas/Integracion/Sincronizacion/Central/BorradorYDiferenciasPruebas.cs`.
- Existentes:
- `RutasDelPortalDeSincronizacion.cs` (una línea, junto a la l.42);
- `Sincronizacion.Api/SincronizacionModulo.cs` (registro);
- `Catalogo.Api/CatalogoModulo.cs` (registro). No verifiqué si IT-687 lo toca.
- No tocar: `VersionesEnElCentral.cs` ni `PortalAlcancePruebas.cs`. La prueba con dos organizaciones va en el archivo nuevo, si la cobertura de seguridad lo admite (no verificado). Si no, esperar a que se fusionen 517 e IT-687.

**F2 · Publicar y restaurar desde el portal** (compleja, dinero y seguridad). Depende de F1.
- Existentes: `VersionesEnElCentral.cs` (huella, idempotencia, guardar `huella_borrador`), `RutasDeVersionesDelPortal.cs` (los POST con `ConfirmacionRecienteDelPortal`) y `Pruebas/…/Central/VersionesPruebas.cs`.
- Nuevos: la migración `database/migrations/syn/0023_huella_del_borrador.sql` (confirmar el número al lanzarla; 517 podría traer una migración por lo pendiente de IT-683) y `PublicacionDelPortalPruebas.cs`.
- Mutaciones que deben morir:
- publicar sin comparar la huella;
- comparar contra una lectura distinta de la que se publica;
- crear un número en la repetición;
- publicar sin segundo factor reciente.

**F3 · Política en el portal (borrador)** (compleja, dinero). Puede ir en paralelo a F1 y F2, salvo la línea de mapeo.
- Existentes: `Catalogo.Aplicacion/PreciosDeSucursal.cs` (sobrecargas con `SesionDeOficina`) y `Catalogo.Aplicacion/Comun.cs` (origen sin PC).
- Nuevos: `Catalogo.Api/RutasDePreciosDelPortal.cs` y `Pruebas/Integracion/Catalogo/PoliticaEnElPortalPruebas.cs`.
- El mapeo va donde IT-687 mapee las rutas de CAT del portal (`AnfitrionCentral.cs`), así que se lanza **después de IT-687**.
- No tocar: `RutasDePreciosDeSucursal.cs`, que sigue cerrado con enlace.

**F4 · Confirmación N3 en la sucursal** (compleja, seguridad). Después de F2, porque toca el mismo archivo.
- Nuevos: la migración `syn/0024_version_en_espera.sql` (CHECK de `syn_version_recibida` y `syn_version_sucursal`), `Sincronizacion.Api/RutasDeVersionesDeLaSucursal.cs`, `Catalogo.Aplicacion/Sincronizacion/EvaluadorDeCambioDePrecios.cs` y sus pruebas.
- Existentes: `VersionesEnLaSucursal.cs`, `VersionesEnElCentral.cs` (`VersionesDelLatido`), `RecepcionDelCentral.cs` (el campo opcional del latido), `DeclaracionSincronizacion.cs` (permiso) y `SincronizacionModulo.cs`.
- La interfaz del evaluador va en el mismo archivo nuevo de F1.

**F5 · Pantallas del portal** (después de que se fusione 518, porque comparten `portal.rutas.ts`, `marco-del-portal.ts` y `portal.mensajes.ts`).
- **F5a · Versiones y diferencias** (simple, solo lectura): nuevos `bibliotecas/portal/versiones.servicio.ts`, `versiones.tipos.ts` y `pantallas/versiones.ts`, con sus spec.
- **F5b · Publicar y política** (compleja): nuevos `pantallas/publicar-version.ts` y `pantallas/politica-de-precios.ts`, con sus spec; usa `formulario-segundo-factor.ts`. Reutilizar el formulario de `aplicacion/src/app/catalogo/politica-sucursal-formulario.ts` si se puede mover a `ui` (no verificado).

**F6 · Confirmar o rechazar en la sucursal** (simple: el servidor hace cumplir la regla). Una pantalla en `aplicacion/` (ruta no verificada). Depende de F4.

## (4) Solo Ortega puede darlo (no lo inventé)
- **DP-26:** el porcentaje mínimo y máximo de cada política, por lista y, si quiere, por categoría.
- **DV2-13:** qué listas admiten precio de sucursal. Sin política capturada no hay precio de sucursal.
- **N3:** el umbral, y si se mide por proporción de precios que cambian, como propongo, o por magnitud de una baja (un intruso podría bajar pocos precios mucho).
- **Precio de sucursal desde el portal:** si quiere que la oficina lo ponga, cambia DV2-10. Por ahora se queda en la sucursal.
- **§7.3:** si acepta que el mismo administrador autorice un precio bajo el costo con segundo factor.
- **Llaves de firma de versiones:** la llave privada del central y la pública de confianza de cada sucursal (D-503-1). Son secretos de producción y DEC-265 no los cubre. Sin la pública, la sucursal rechaza toda versión.
- **N4:** cómo quiere enterarse de que una versión quedó en espera o fue rechazada.

## No verificado
- Si el canal del portal admite `.Idempotente()`.
- Qué mecanismo hay para parámetros por sucursal que no viajen en la versión.
- Si la prueba de cobertura exige `PortalAlcancePruebas.cs` o admite un archivo nuevo.
- El número libre de migración en SYN frente a las ramas abiertas.
- El nivel de aislamiento de `IConexionOperacion`; la atomicidad de la huella supone lectura repetible.
- Si `IAutorizaciones.ExigirAsync` funciona sin `SesionActual` y si permite autorizarse a uno mismo.
- Si IT-687 toca `CatalogoModulo.cs`.
- El contenido actual de las ramas remotas 516 a 519; usé `git diff` contra `origin/main`.

### Critical Files for Implementation
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/VersionesEnElCentral.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/VersionesEnLaSucursal.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Aplicacion/PreciosDeSucursal.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Aplicacion/Sincronizacion/CapturaDeCatalogo.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Api/RutasDelPortalDeSincronizacion.cs
