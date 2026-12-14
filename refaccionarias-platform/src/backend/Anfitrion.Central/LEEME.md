# Anfitrion.Central — resumen

Arranque del central (SPEC-SYN-002 §14; SPEC-SYN-003). Solo existe simulado, en proceso y en la CI (DEC-138): el instalador no lo despliega.

- **Rutas:** `/api/v1/salud`, enlace `/api/v1/syn/enlace/*` (`RutasDelEnlace`), portal `/api/v1/portal/*` (`RutasDelPortal`, Core.Api/Portal).
- **Canal:** `UseForwardedHeaders` (solo si hay proxies) → `CanalDelCentral` (correlación y error uniforme) → descompresión y gzip.
- **Migraciones:** `MigracionesDelCentral` migra todos los módulos del producto (`DelProducto`) y registra permisos.
- **Comando:** `crear-operador --correo C --organizacion ID` (`ComandosDelCentral`): migra, valida las llaves del portal y emite una invitación de un solo uso.
- **Comando (IT-614):** `invitar-administrador --correo C (--organizacion ID | --nombre N)`: invitación `organizacion` del primer administrador; con `--nombre` crea la organización si no existe otra con ese nombre.
- **Rutas del portal de otros módulos (IT-614, D2):** `RutasDelPortalDeSincronizacion` (código de enlace, suspender y revocar; estado de las sucursales, IT-623) se mapea en `portal.MapGroup("").ConSesionDePortal()`.
- **Estado de las sucursales (IT-623, SPEC-SYN-003 §7.5):** el central registra `ConsultarEstadoDeSucursales` y `OpcionesDeMonitoreo` (`Plataforma:Sincronizacion:Monitoreo:MinutosSinConexion`, 20 por omisión, técnico revisable, D1), no `SincronizacionModulo` (D5). Prioridad: `sinEnlace` (sin enlace vigente o `porEnlazar`) → `conError` (alerta, desfase marcado o `syn_revision` en `enRevision`) → `actualizacionNecesaria` (`Enlace:VersionMinima`) → `sinConexion` (nunca llamó o más del plazo) → `atrasada` (pendientes + recibido − aplicado > `Enlace:EventosPorLote`, D2) → `alDia`. Lee solo tablas de SYN con la empresa del alcance; el nombre de la sucursal lo pone la pantalla (D4). Suspender y revocar ya buscan el enlace vigente en la capa de aplicación (`CambiarEstadoDelEnlace.SuspenderDeSucursalAsync`/`RevocarDeSucursalAsync`).

## Configuración obligatoria y de seguridad (IT-606)
- `Plataforma:Portal:LlaveDeSecretos` (32 bytes, Base64) y `Plataforma:Portal:ClaveAdicional` (≥ 32 bytes, Base64): sin ellas el central **no arranca** (`ValidateOnStart`) y el comando termina con 1. Fuera de la base y del repositorio.
- `Plataforma:Central:ProxiesDeConfianza`: lista de IP o redes CIDR del proxy inverso (arreglo `:0`, `:1`… o texto separado por comas). Solo de ellas se cree `X-Forwarded-For`/`-Proto` (un salto). Vacía: no se cree ningún encabezado; el origen de los límites del portal es la conexión. Ojo: el middleware de ASP.NET Core con listas vacías confía en todos; por eso sin proxies no se instala.
- Códigos de recuperación: se guarda HMAC-SHA256 del código normalizado con una llave derivada (HKDF, uso `portal.codigos-de-recuperacion.v1`) de `ClaveAdicional`. Cambiar la clave invalida contraseñas y códigos.

## Pruebas
`EscenarioCentral` (Pruebas/Integracion/Sincronizacion/Central) genera las dos llaves al correr; una prueba las quita o cambia en sus ajustes. Es el único arranque del central en pruebas, junto con el comando en `Core/PortalAccesoPruebas`.
