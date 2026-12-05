# IT-215 — Segunda revisión de permisos (DEC-170, Opus)

**Veredicto: PASA.** Revisado `ee6d3898` (cambio en `84f6ea56`), solo lectura, sin compilar ni correr pruebas. Criterio: DEC-209 H2.

**Otras vías para cambiar el margen mínimo (ninguna abierta)**
- Escritura única: el único `INSERT`/`UPDATE` sobre `cat_margen_minimo` es `AdministrarMargenes.FijarAsync` (`MargenYEquivalencias.cs:78` y `:103`), y su único llamador es `PUT /cat/margenes-minimos` (`RutasDeConceptos.cs:39`, `:138`).
- Importación y cambio masivo: no tocan el margen; `ListasYPrecios.cs:787` y `:835` (`IMargenesMinimos`) solo lo leen.
- SYN y CORE no escriben tablas `cat_`. El contrato `IMargenesMinimos` es solo de lectura.
- `PermisosDelActor` concede todo en segundo plano (`Comun.cs:105`), pero ningún proceso de fondo llama a `FijarAsync`.

**Rutas más abiertas o rotas: ninguna**
- `GET /cat/margenes-minimos` sigue con `cat.costo.consultar` (`RutasDeConceptos.cs:37`). El `PUT` solo se endurece: la ruta exige `cat.precio.administrar` (empresa, `DeclaracionCatalogo.cs:54`) y el caso de uso exige el costo antes de validar o escribir (`MargenYEquivalencias.cs:45`), con 403 `core.permiso.denegado`.
- El alcance de empresa lo aplica CORE (`PermisosDeLaSesion.cs:26` con `PermisosDeAdministracionDeclarados`). La prueba de sucursal mete el permiso directo en la fila del rol: cubre lo que la asignación no deja hacer.
- Idempotencia: la clave vale por usuario y ruta (`IdempotenciaMiddleware.cs:122`). Una respuesta guardada no la repite otro usuario.
- Las pruebas que escriben el margen (`PreciosPruebas.cs:134`, `ConfirmacionDeVentaPruebas.cs:193`, `ConjuntoDeMargenesParaReportes.cs:38`) usan el administrador, que trae los dos permisos.
- La rama no está al día con main (82 commits atrás), pero main no cambió ningún archivo de la reserva desde `86dafed0`.

**Pantalla coherente**
- `puedeCambiar` = costo + precios (`margenes.ts:123`). Controla el botón, la columna «Acciones», la activación por Enter (`abrir`, `:236`) y la acción del estado vacío. Sin precios: «Solo consulta». Sin costo: no pide nada. La ruta y el menú siguen con el costo (`ter-cat/rutas.ts:33`).
- `MargenFormulario` y `fijarMargen` solo se abren desde `margenes.ts`: la pantalla no tiene otra entrada.

**Menores (no bloquean)**
- `catalogo.servicio.ts:181`: el comentario dice «solo con `cat.costo.consultar`». Está fuera de la reserva; lo corrige el coordinador junto con `catalogo-api.md:137` y `:614`, `permisos.md` y `Catalogo/LEEME.md`.
- `permisos.md` marca `cat.precio.administrar` para Gerente, y la semilla no se lo da. Por eso solo el Administrador de empresa cambia el margen: es el efecto que pide DEC-209, y conviene confirmarlo con Ortega.

**No verificado:** compilación, pruebas y las 3 mutaciones (el programador las reporta muertas). CI sin correr: no fusionar sin verde en Linux y Windows.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
