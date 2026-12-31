# Base de datos

Todo cambio de esquema viaja como migración (`EXP/05-data-model/estrategia-migraciones.md` §2). Nadie ejecuta cambios a mano en una base.

```text
database/
  migrations/{modulo}/NNNN_nombre.sql   esquema y datos de referencia, una carpeta por módulo
  migrations/{modulo}/NNNN_nombre.repetible   adjunto de un guion ya publicado (solo cat/0008 y rep/0004)
  seeds/                                 (aún no existe) semillas de instalación
  scripts/                               (aún no existe) guiones de operación de solo lectura
```

## Convención de los guiones

- Nombre `NNNN_nombre_en_minusculas.sql`: cuatro dígitos de orden, guion bajo, palabras con guion bajo. Otro `.sql` se rechaza.
- Un guion aplicado no se edita; un error se corrige con otro guion. Solo hacia adelante: no hay guiones inversos.
- Si un guion publicado falla con datos o no se puede reintentar, otro guion no lo arregla, porque el defectuoso corre antes. Para eso está su adjunto `.repetible`: el ejecutor lo corre en lugar del guion, solo si está pendiente, y anota el guion original. Debe dejar el mismo esquema. Su formato está en `estrategia-migraciones.md` §3.1.
- El ejecutor (`Compartido/Migraciones`) aplica en orden, módulo por módulo siguiendo el grafo de dependencias (CORE primero), y anota cada guion en la tabla `{modulo}_migracion` con la huella SHA-256 de su contenido (los saltos de línea se normalizan, así que el sistema operativo no cambia la huella).
- Si un guion aplicado cambió o desapareció, o un guion nuevo tiene un número menor que uno ya aplicado, el servidor no arranca.
- Regla del expediente (`estrategia-migraciones.md` §2, regla 4): las tablas de todos los módulos se crean siempre, esté o no habilitado el módulo; habilitar es permitir, no instalar. Hoy el ejecutor aplica los guiones de los módulos que el anfitrión tiene cargados (por ahora solo CORE); cada iteración que agrega un módulo lo carga en el anfitrión, y desde entonces sus tablas se crean en toda sucursal. La habilitación por sucursal es de SPEC-CORE-002 y no cambia esto.
- Un guion con error no queda registrado y detiene el arranque. MySQL no revierte el DDL: la vuelta atrás es restaurar el respaldo tomado antes de actualizar.

## Cómo se aplican

El anfitrión de sucursal las aplica al arrancar, desde la carpeta de `Plataforma__Migraciones__Ruta` (en desarrollo, `database/migrations`). Ver `src/backend/LEEME.md`.

## Reversa manual de una migración (syn/0028)

La regla de arriba («solo hacia adelante, no hay guiones inversos») sigue valiendo para el ejecutor. Una sola excepción documentada: `syn/0028` (huella del equipo, ADR-018) tiene un guion de reversa manual en `database/reversas/syn/0028_huella_del_equipo.reversa.sql`, **fuera de `database/migrations/`** para que el ejecutor nunca lo corra.

- **Cuándo:** solo junto con volver a la versión anterior del programa. Con la versión nueva instalada, el arranque aplicaría `0028` otra vez.
- **Cómo:** con el cliente `mysql` y una cuenta que pueda cambiar el esquema, sobre la base de la sucursal: `mysql … < database/reversas/syn/0028_huella_del_equipo.reversa.sql`.
- **Qué hace:** se niega (`SIGNAL`) si hay una PC `activa` o `suspendida` con huella y sin clave pública; esas PCs se revocan antes desde Administración (revocar no borra datos). Si no, copia las huellas a `syn_dispositivo_huella_respaldo` (que se conserva), quita las columnas, el índice y los CHECK nuevos, restaura el CHECK original y borra la fila de `0028` de `syn_migracion`; sin esto la versión anterior no arranca.
- La otra vuelta atrás, la de siempre, sigue siendo restaurar el respaldo tomado antes de actualizar.
