# Servidor de sucursal (backend)

ASP.NET Core sobre .NET 10 y MySQL 8.4. Acceso a datos con Entity Framework Core 10.0.15 y el proveedor `Microting.EntityFrameworkCore.MySql` 10.0.14 (MIT, sobre MySqlConnector 2.6.2; ADR-014). Solución `Plataforma.sln`, espacios de nombres `Plataforma.*`. Código, nombres y comentarios en español. Nada depende de un sistema operativo: los comandos son los mismos en Linux, macOS y Windows (cambia solo cómo se cargan las variables, abajo).

## Requisitos

- SDK de .NET **10.0.404** o un parche posterior de la misma versión (lo fija `global.json`). Verifique con `dotnet --version` desde esta carpeta.
- Docker, con Compose, para el MySQL de desarrollo y para las pruebas de integración.

## Levantar el servidor

Desde `refaccionarias-platform/src/backend`:

```bash
# 1. Variables: copie el ejemplo y, si quiere, cambie la contraseña (en las dos partes donde aparece).
cp desarrollo/.env.ejemplo desarrollo/.env

# 2. MySQL de desarrollo en contenedor (espera a que esté sano).
docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml up -d --wait

# 3. Cargue las variables en su terminal.
set -a; . desarrollo/.env; set +a            # bash o zsh
# PowerShell:
#   Get-Content desarrollo/.env | Where-Object { $_ -match '^[^#].*=' } | ForEach-Object { $n,$v = $_ -split '=',2; Set-Item "env:$n" $v.Trim("'") }

# 4. Arranque. Aplica las migraciones y escucha en ASPNETCORE_URLS.
dotnet run --project Anfitrion.Sucursal
```

Compruebe: `curl http://127.0.0.1:5080/api/v1/core/salud` devuelve `{"estado":"ok","servidor":"ok","baseDatos":"ok"}`.
Con la base detenida (`docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml stop`) devuelve `"estado":"degradado"`.

Cada respuesta trae el encabezado `X-Correlacion` (el que usted envíe, si es válido, o uno nuevo).

Para apagar: `Ctrl+C` en el servidor y `docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml down` (agregue `-v` para borrar los datos).

## Configuración (variables de entorno)

| Variable | Qué es |
|---|---|
| `Plataforma__BaseDatos__CadenaConexion` | Cadena de conexión a MySQL. Obligatoria. No lleve `GuidFormat`: el código agrega `GuidFormat=Binary16` (identificador en `BINARY(16)`, orden de tiempo). Con otro formato u `OldGuids=true` el servidor no arranca. |
| `Plataforma__Migraciones__Ruta` | Carpeta con una subcarpeta por módulo (`database/migrations`). Obligatoria. |
| `Plataforma__Migraciones__EjecutarAlArrancar` | `true` por omisión. |
| `ASPNETCORE_URLS` | Dirección y puerto de escucha. |

El servidor **no arranca** si: falta alguna de las dos obligatorias; una ruta no declara su permiso (o su marca "sin sesión"); la declaración de módulos tiene un ciclo; la cadena de conexión pide un formato de identificador distinto de `Binary16`; o una migración ya aplicada fue modificada. El motivo sale en el registro.

## Compilar, probar y revisar

```bash
dotnet build Plataforma.sln                          # sin advertencias: son errores
dotnet format Plataforma.sln --verify-no-changes     # estilo y formato (análisis estático)
dotnet test Pruebas/Unitarias
dotnet test Pruebas/Arquitectura
dotnet test Pruebas/Integracion                      # necesita Docker: levanta MySQL 8.4 desechable
dotnet test Plataforma.sln                           # todo junto
```

La integración continua (`.github/workflows/backend.yml`) corre lo mismo más la detección de secretos con gitleaks.

## Estructura

```text
Compartido/             resultado y error, reloj, identificador v7, declaración de módulo, ejecutor de migraciones
Anfitrion.Sucursal/     arranque, correlación, formato de error, verificación de rutas, migraciones al arrancar
Modulos/Core/           Core.Contratos · Core.Dominio · Core.Aplicacion · Core.Infraestructura · Core.Api
Pruebas/Unitarias/      reglas puras
Pruebas/Arquitectura/   fronteras entre módulos y núcleo sin giro (con casos de violación deliberada)
Pruebas/Integracion/    anfitrión en memoria + MySQL desechable; salud, correlación, permisos, migraciones
desarrollo/             MySQL de desarrollo y variables de ejemplo
```

## Reglas que el código hace cumplir

- Una ruta se mapea con `.RequierePermiso("modulo.recurso.accion")` o `.SinSesion()` y debe estar en la declaración de su módulo; si no, el servidor no arranca. Hoy solo se declara; la evaluación llega con la sesión.
- Las pruebas de arquitectura vigilan que un módulo use de otro solo su `Contratos`, que solo dependa de lo que permite el grafo de `arquitectura-modular.md` §3 (tabla en `Pruebas/Arquitectura/Reglas/TablaDeModulos.cs`), que dominio y aplicación no usen infraestructura ni API, y que CORE no mencione el giro.
- La versión de MySQL (8.4) se escribe solo en `Compartido/Configuracion/VersionMySql.cs`; una prueba de arquitectura vigila que nadie más la escriba con números.
- Las migraciones son guiones numerados en `database/migrations/{modulo}` (ver `database/LEEME.md`).
- Para pruebas de integración de un módulo nuevo: herede de `PruebaDeIntegracion` (`Pruebas/Integracion/Base`).
