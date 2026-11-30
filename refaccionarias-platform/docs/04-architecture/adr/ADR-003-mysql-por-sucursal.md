# ADR-003: MySQL 8 como único motor, una base por sucursal

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-042 (confirmado, DEC-058); C-02

## Contexto

Las fuentes mezclan MySQL y MariaDB. Divergen en tipos y funciones; soportar ambos duplica pruebas.

## Decisión

MySQL 8 con motor transaccional. Una base por servidor de sucursal y una base central. Todas las tablas en una sola base, con prefijo de módulo. Juego de caracteres utf8mb4. Migraciones versionadas por módulo.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| MariaDB | Viable; se descarta solo por elegir uno. Si el cliente ya opera MariaDB, la decisión puede invertirse antes de programar, no después. |
| Una base por módulo | Impediría transacciones atómicas entre módulos. |
| Motor embebido en la terminal | Corresponde al nivel 2 de operación sin conexión, fuera de las primeras entregas. |

## Consecuencias

- Transacciones entre módulos sin coordinación distribuida.
- El prefijo por módulo hace visible a quién pertenece cada tabla y permite verificar llaves foráneas entre módulos.
- Se fija la versión menor soportada en la guía de instalación.
