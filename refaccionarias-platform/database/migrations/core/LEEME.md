# Migraciones del módulo CORE

Aquí van los guiones `NNNN_nombre.sql` de CORE. Las tablas de CORE entran con el código que las usa, en las iteraciones de SPEC-CORE-001 y SPEC-CORE-002 (regla 4 del flujo de implementación).

| Guion | Qué crea | Iteración |
|---|---|---|
| `0001_organizacion_empresa_sucursal.sql` | `core_organizacion`, `core_empresa`, `core_sucursal` | IT-004 |

Las tablas de CORE llevan el prefijo `core_`; la tabla de control del ejecutor es `core_migracion`.
Ver `../../LEEME.md` para las reglas.
