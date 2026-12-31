# Estrategia de migraciones

Fase 3 — 2026-11-29 — Estado: PROPUESTO

## 1. Objetivo

Que cualquier base —la de una sucursal nueva, la de una sucursal en operación y la central— llegue al mismo esquema por el mismo camino, de forma repetible y sin intervención manual (NFR-MAN-04).

## 2. Reglas

1. **Solo migraciones cambian el esquema.** Nadie ejecuta cambios a mano en una base.
2. **Una serie de migraciones por módulo**, con su propia tabla de control. Cada migración tiene un número de orden y un nombre que dice qué hace.
3. **El orden entre módulos sigue el grafo de dependencias** (`04-architecture/arquitectura-modular.md` §3): primero CORE, después las bases, después los que dependen de ellas.
4. **Las tablas de todos los módulos se crean siempre**, esté o no habilitado el módulo. Habilitar es permitir, no instalar. Así todas las sucursales tienen el mismo esquema y no hay migraciones condicionales.
5. **Una migración aplicada no se edita.** Un error se corrige con otra migración.
6. **Solo hacia adelante.** La vuelta atrás de una actualización fallida es restaurar el respaldo tomado justo antes; no se mantienen migraciones inversas.
7. **Compatibles con la versión anterior del código** cuando la actualización puede ser gradual: los cambios que rompen se hacen en dos pasos (sección 4).
8. **Los datos de referencia viajan como migraciones de datos** (permisos, definiciones de parámetros, módulos, catálogos de plataforma). Los datos de configuración de cada empresa, no: esos son semillas o carga inicial.

## 3. Tipos de contenido

| Tipo | Ejemplo | Cómo viaja | Carpeta prevista |
|---|---|---|---|
| Esquema | Crear `inv_movimiento` | Migración del módulo | `database/migrations/{modulo}` |
| Datos de referencia de plataforma | Permisos, definiciones de parámetros, tipos de movimiento | Migración de datos del módulo | `database/migrations/{modulo}` |
| Semilla de instalación | Roles semilla, formas de pago comunes, tipos de unidad, listas de verificación base | Semilla idempotente, aplicada al crear una empresa | `database/seeds` |
| Datos de demostración y de prueba | Productos y clientes ficticios | Semilla separada; nunca en producción | `database/seeds/demo` |
| Carga inicial del cliente | Productos, precios, clientes, existencias de apertura | Importaciones de la aplicación, con validación y registro | No es migración |
| Guiones de operación | Verificación de saldos, reporte de huérfanos | Guiones de solo lectura | `database/scripts` |

`database/migrations/` existe desde la iteración IT-001. Las demás carpetas se crean cuando tengan contenido.

### 3.1 Mecanismo construido (IT-001, DEC-061)

- Las migraciones son guiones SQL numerados en `database/migrations/{modulo}`. No se usan las migraciones generadas por el ORM.
- Un ejecutor propio las aplica al arrancar el servidor, en el orden del grafo de dependencias, con una tabla de control por módulo (`{modulo}_migracion`) y un candado para que dos arranques no migren a la vez.
- De cada guion aplicado se guarda una huella. Si un guion ya aplicado se modifica, el arranque se detiene (regla 5).
- Un guion que falla detiene el arranque.
- **Guiones que agregan llaves foráneas** (IT-1301, NFR-INT-04), desde `ven/0018`:
  - Declaran cada relación en una línea `-- huerfanas: tabla.columna -> referida.columna`. Antes de ejecutar el guion, el ejecutor busca las filas de todas esas relaciones que apuntan a un registro que no existe. Si hay alguna, no ejecuta nada, no anota el guion y dice tabla, columna, total y hasta 20 filas por relación, solo con identificadores. Una declaración mal escrita detiene la migración.
  - Una huérfana nunca se corrige ni se borra sola, y no hay un comando que lo haga: el mensaje pide no continuar, hacer un respaldo y avisar al soporte.
  - Se pueden repetir: un bloque por tabla consulta `information_schema` y solo ejecuta el `ALTER TABLE` (índice y llave juntos) si la llave no existe con esa misma definición (columna, tabla referida y reglas), no solo con ese nombre. Usan `SET @variable`, `PREPARE` y `EXECUTE`, que viven en la sesión y no crean rutinas; el ejecutor abre su conexión con `AllowUserVariables`.
  - Sucursal y central aplican el mismo guion, con la misma huella. Una llave que el central no debe llevar se declara `-- huerfanas solo sucursal: …` y su bloque consulta `@modo_central`, que el ejecutor fija antes de cada guion (1 en el central, 0 en la sucursal): en el central no se buscan sus huérfanas, no se crea la llave y, si ya existía, se quita. Hoy son las tres de cliente de `ven/0018`: el central puede recibir la venta de un cliente que quedó en revisión.
  - No usan `foreign_key_checks`: apagado, MySQL acepta las huérfanas en silencio.
  - El tiempo de comando (600 s) cubre cada búsqueda y el guion completo.
- **Adjunto repetible de un guion ya publicado** (IT-1305), para un guion que falla o no se puede reintentar y que la regla 5 no deja editar:
  - Es un archivo con el mismo nombre y extensión `.repetible`, en la misma carpeta. El guion no cambia ni un byte. Hoy lo tienen `cat/0008` y `rep/0004`.
  - Primera línea: `-- sustituye: ` y la huella SHA-256 completa del guion. Después, sus relaciones `-- huerfanas: …` (al menos una) y un bloque repetible por tabla, como arriba.
  - Solo se usa si el guion está pendiente: el ejecutor compara la huella declarada, busca las huérfanas, ejecuta el adjunto en lugar del guion y anota el orden, el nombre y la huella **del guion**. Si el adjunto falla, el mensaje nombra el guion y el adjunto. Una base que ya lo aplicó no cambia, y una versión anterior del programa sigue reconociendo la base.
  - Debe dejar el mismo esquema que el guion, en la sucursal y en el central, y una prueba lo compara. Por eso no usa `@modo_central` ni `solo sucursal` si el guion no distinguía: los centrales que ya lo aplicaron quedarían con otro esquema.
  - Un adjunto sin su guion, con el nombre mal escrito, sin `-- sustituye:` o sin relaciones detiene la migración aunque el guion ya esté aplicado. Con otra huella la detiene solo si el guion está pendiente.
- Los guiones no admiten rutinas almacenadas (no hay soporte de `DELIMITER`). El expediente no las pide.
- **Diferencia con la regla 4:** hoy el ejecutor aplica los guiones de los módulos que el anfitrión tiene cargados, que por ahora es solo CORE. ADR-014 (D4) la resolvió en IT-004: el ejecutor migra todos los módulos del producto (`ModulosDeSucursal.DelProducto`), estén o no cargados; habilitar un módulo es un permiso, no una instalación.
- **Ruta de migraciones** (IT-004): una ruta relativa en `Plataforma:Migraciones:Ruta` se resuelve contra la raíz de contenido del anfitrión, no contra el directorio de trabajo. Si la carpeta raíz no existe, el arranque se detiene. Una carpeta de módulo sin guiones es válida.
- **Primera migración de negocio:** `core/0001` (organización, empresa y sucursal).
- **Sin lógica en la base** (ADR-014, D4): los guiones no crean procedimientos almacenados, funciones, disparadores ni eventos programados.
- **Arrancar sin migrar** (ADR-014, D5): en producción, `EjecutarAlArrancar = false` significa «solo verificar». Si falta un guion o alguno cambió, el servidor no arranca.
- **Identificadores** (ADR-014, D3): columnas `BINARY(16)` en orden RFC 9562; en los guiones, `UUID_TO_BIN(x)` y `BIN_TO_UUID(x)`, sin intercambio. Desde IT-003, `GuidFormat=Binary16` lo impone el código (`CadenaConexionPlataforma`) y una cadena con otro formato detiene el arranque. El ejecutor de migraciones aún usa la cadena sin normalizar; se decide en la iteración 3.
- **Esquema y ORM** (ADR-014, D2): el esquema lo definen los guiones; una prueba compara el modelo de cada contexto de datos con el esquema.

## 4. Cambios que rompen compatibilidad

| Cambio | Procedimiento |
|---|---|
| Renombrar una columna | Agregar la nueva, copiar, usar ambas una versión, quitar la anterior en la versión siguiente |
| Hacer obligatoria una columna | Agregar opcional, rellenar, volver obligatoria |
| Dividir una tabla | Crear la nueva, copiar, cambiar lecturas, cambiar escrituras, retirar |
| Cambiar el significado de un valor | No se cambia: se agrega un valor nuevo |
| Cambiar el cuerpo de un evento | Nueva versión del tipo de evento; el central acepta la actual y la anterior (NFR-ACT-02) |

## 5. Ejecución

| Momento | Qué ocurre |
|---|---|
| Instalación | Base vacía → todas las migraciones → semillas → asistente de primera configuración |
| Actualización | Respaldo automático → detener servicio → migraciones pendientes → arrancar → verificación de salud y de saldos |
| Integración continua | Dos pruebas: base vacía hasta la última versión; y copia del esquema de la versión anterior hasta la última |
| Central | Mismo procedimiento. Se actualiza **antes** que las sucursales, porque acepta eventos de la versión anterior |

Las migraciones que pueden tardar (índices en tablas grandes, rellenos masivos) se marcan como largas; la actualización avisa la duración estimada y se programa fuera del horario de operación.

## 6. Migraciones de datos de negocio

Cuando una versión cambia cómo se guarda un dato de negocio (por ejemplo, introducir una clasificación obligatoria):

- La migración es idempotente y reanudable.
- Registra cuántas filas tocó.
- No altera tablas de solo inserción (`inv_movimiento`, `core_bitacora`, eventos): esas nunca se reescriben. Si su estructura cambia, las filas anteriores conservan su forma y el código lee ambas.

## 7. Verificación después de migrar

1. Todas las tablas de control de migraciones están en la versión esperada.
2. Saldo de inventario igual a la suma de movimientos.
3. Sin folios duplicados.
4. Sin referencias genéricas huérfanas.
5. Punto de salud en verde.

Si alguna falla, la actualización se declara fallida y se restaura el respaldo.

## 8. Relación con la aprobación del modelo

No se escribe ninguna migración hasta aprobar el modelo de datos. Después, cada especificación aprobada indica en su plan técnico qué migraciones agrega (`10-sdd/plantillas.md`). La primera migración de cada módulo incluye desde el inicio las columnas de aislamiento, origen e identificador global (recomendación 5 de la Fase 1).
