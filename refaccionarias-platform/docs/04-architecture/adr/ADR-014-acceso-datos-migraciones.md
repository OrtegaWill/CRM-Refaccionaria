# ADR-014: Acceso a datos y migraciones

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-066)
- **Fecha**: 2026-11-30
- **Origen**:
  - recomendación del aprobador en IT-001;
  - pendientes 7 a 12 y 20 de `docs/iteraciones/IT-001.md`, en la raíz del repositorio;
  - DEC-061 y DEC-062;
  - ADR-003 y ADR-004;
  - `05-data-model/estrategia-migraciones.md` §3.1.

Complementa a ADR-003 y ADR-004; no los reemplaza. Reemplaza la elección de Pomelo 9 que fijó DEC-062.

## Contexto

IT-001 construyó el acceso a datos con Entity Framework Core 9 y Pomelo 9 sobre .NET 10 (DEC-062). También construyó un ejecutor propio de guiones SQL por módulo (DEC-061). Antes de crear la primera tabla de negocio, que llega en la iteración 3, hay que fijar seis cosas. Corregirlas después obliga a migrar datos o a reescribir cada módulo.

**1. El ORM está fuera de soporte.** Verificado el 2026-11-30 en fuentes oficiales:

- Microsoft terminó el soporte de Entity Framework Core 9 el **10 de noviembre de 2026**, junto con .NET 9. Desde entonces no recibe correcciones de seguridad.
- La versión 10 del ORM acompaña a .NET 10, que es de soporte largo y tiene soporte hasta noviembre de 2028.
- NuGet no tiene ninguna versión 10 de Pomelo: la última publicada es la 9.0.0. Su trabajo para la versión 10 sigue abierto en GitHub, sin fecha.
- Existe `Microting.EntityFrameworkCore.MySql`, una bifurcación de Pomelo que se mantiene activamente. Tiene licencia MIT y la misma forma de uso (`UseMySql`), y está construida sobre MySqlConnector.
  - Su versión 10.0.14, publicada el 2026-10-29, apunta a .NET 10 y a la versión 10 del ORM.
  - Ya publicó también una versión 11 para .NET 11.
- El proveedor de Oracle sigue descartado por su licencia GPL-2.0 (DEC-062).

**2. Formato del identificador.** ADR-004 pide un UUID versión 7 guardado en 16 bytes. El proveedor, por omisión, guarda el identificador como texto de 36 caracteres. Eso duplica el tamaño de cada llave y de cada índice, y no garantiza que el orden de los bytes siga el orden del tiempo.

**3. Arrancar sin migrar.** La opción `Plataforma:Migraciones:EjecutarAlArrancar = false` existe para que las pruebas simulen una base caída: con ella, el servidor arranca sin tocar la base. Hoy también está disponible en producción. Un servidor así podría operar contra un esquema viejo.

**4. Regla 4 de la estrategia de migraciones.** La regla dice que las tablas de todos los módulos se crean siempre. El ejecutor, en cambio, solo migra los módulos que el anfitrión tiene cargados.

**5. Versión de MySQL.** ADR-003 dice «MySQL 8». La construcción usa la serie 8.4, y la versión del servidor quedó escrita en el código de cada módulo.

**6. Varios contextos de datos en una transacción.** Cada módulo tendrá su contexto de datos. ADR-005, ADR-009 y ADR-011 exigen que una operación que toca varios módulos, su evento de la bandeja de salida y su clave de idempotencia se confirmen en una sola transacción. Hasta ahora no estaba escrito cómo se logra.

## Decisión

### D1. ORM y proveedor

- **Componentes:**
  - .NET 10;
  - **Entity Framework Core 10**;
  - el proveedor **`Microting.EntityFrameworkCore.MySql` 10.0.x** (MIT), sobre MySqlConnector (MIT).
- **Versiones:** se fijan exactas en `Directory.Packages.props`, y la prueba de licencias las vigila.
- **Pomelo oficial:** si Pomelo publica una versión 10, puede volverse a él con un cambio de paquete. Las dos comparten forma de uso, así que no hace falta otro ADR, pero el cambio debe pasar la batería completa.
- **.NET 11:** no se adopta, porque es de soporte corto. La plataforma se queda en .NET 10 (soporte largo) mientras no haya un ADR que diga otra cosa.
- **Condición de salida:** si la bifurcación deja de publicar correcciones durante más de seis meses, o si una vulnerabilidad sin corregir afecta al proveedor, se pasa a MySqlConnector con SQL escrito a mano, solo en la capa de infraestructura. El código de dominio y de aplicación no conoce el ORM, así que ese cambio no lo toca.

### D2. Contextos de datos y transacción

- **Un contexto por módulo.** Cada módulo tiene un contexto de datos propio que mapea solo sus tablas, las de su prefijo. Ningún contexto mapea tablas de otro módulo (ADR-001, ADR-005).
- **El esquema lo definen los guiones SQL.** No se usan las migraciones que genera el ORM. Una prueba de integración compara el modelo de cada contexto con el esquema que dejan los guiones y falla si difieren.
- **Una sola transacción por petición.** Una operación de escritura usa una conexión y una transacción por petición, compartidas por los contextos de todos los módulos que participan. En esa misma transacción quedan:
  - las escrituras de negocio;
  - el evento de la bandeja de salida (ADR-009);
  - el registro de idempotencia (ADR-011).

  Ningún módulo abre su propia transacción dentro de otra.
- **Consultas pesadas.** Los reportes y las consultas grandes pueden usar SQL escrito a mano sobre las tablas del propio módulo. Los datos de otro módulo se obtienen solo por su contrato.

### D3. Identificador en la base

- **Tipo de columna.** Toda llave primaria o foránea con identificador global es **`BINARY(16)`**. Nunca `CHAR(36)`.
- **Orden de bytes.** Se usa el orden del RFC 9562 (big-endian): la cadena de conexión fija `GuidFormat=Binary16`. Así, el orden de los bytes en la base coincide con el orden de generación del UUID versión 7 y los índices crecen al final.
- **En los guiones SQL.** Se usa `UUID_TO_BIN(x)` sin el parámetro de intercambio y `BIN_TO_UUID(x)` para leer.
- **Prueba obligatoria.** Antes de la primera tabla de negocio, una prueba de integración verifica que:
  - los identificadores generados, guardados y leídos con `ORDER BY` salen en el orden en que se generaron;
  - un identificador escrito por la aplicación y leído con `BIN_TO_UUID` es el mismo texto.
- **Nota a ADR-004.** El generador es estrictamente creciente solo dentro de un proceso. Entre sucursales, o entre procesos del central, el orden es aproximado por tiempo. Nada depende de un orden global estricto: el orden legible lo da el folio, y el de sincronización, la bandeja de salida.

### D4. Migraciones

- **Mecanismo.** Se confirma el de DEC-061: guiones SQL numerados por módulo en `database/migrations/{modulo}`, con un ejecutor propio, una tabla de control por módulo, una huella por guion y un candado.
- **Regla 4 de la estrategia.** El ejecutor migra **todos los módulos del producto**, no solo los habilitados.
  - El anfitrión distingue dos listas:
    - los módulos que el producto contiene, que se migran siempre;
    - los módulos habilitados para la empresa, que es un permiso en tiempo de ejecución y no instala nada.
  - Se corrige el ejecutor en la iteración 3, antes de que exista un segundo módulo.
- **Sin lógica en la base.** Los guiones no crean procedimientos almacenados, funciones, disparadores ni eventos programados de MySQL. La lógica vive en la aplicación, donde la prueban las pruebas y la verifica la arquitectura. Es la regla de hoy, no una limitación del ejecutor: un cambio necesitaría un ADR.

### D5. Arrancar sin migrar

La opción se conserva, con este significado:

| Entorno | `EjecutarAlArrancar = true` (por omisión) | `EjecutarAlArrancar = false` |
|---|---|---|
| Desarrollo y pruebas | Aplica los guiones pendientes | No toca la base. Sirve para simular una base caída |
| Producción | Aplica los guiones pendientes | **Solo verifica.** El servidor comprueba que cada guion de cada módulo esté aplicado y con la misma huella. Si falta uno o alguno cambió, no arranca y dice cuál |

- **Para qué sirve en producción.** Permite que el instalador o un operador apliquen las migraciones en un paso aparte, después del respaldo (`estrategia-migraciones.md` §5). Ningún servidor de producción opera nunca contra un esquema distinto al de su código.
- **Si la base no responde al verificar,** se aplican los reintentos acotados de DEC-063.

### D6. Versión de MySQL

- **Serie soportada:** **MySQL 8.4**, la serie de soporte largo, desde 8.4.0. La usan el desarrollo, la integración continua y la guía de instalación.
- **Dónde se declara:** la versión que se pasa al proveedor se declara una sola vez, en la configuración compartida de infraestructura, y no en cada módulo.
- **Cambio de serie:** pasar a otra serie de soporte largo requiere un ADR nuevo y probar en la integración continua las dos series durante la transición.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Seguir con Entity Framework Core 9 y Pomelo 9 hasta que salga Pomelo 10 | Ya está fuera de soporte desde el 10 de noviembre de 2026, sin fecha de salida de Pomelo 10. Liberar E1 sobre un ORM sin correcciones de seguridad en servidores de clientes no es aceptable |
| Proveedor de Oracle (`MySql.EntityFrameworkCore`) | Licencia GPL-2.0, ya descartada en DEC-062 |
| Sin ORM desde ahora: MySqlConnector con SQL escrito a mano | Viable y sin dependencia de terceros, pero multiplica el código de cada módulo y pierde el seguimiento de cambios y el control de concurrencia que ya da el ORM (ADR-011). Queda como condición de salida de D1 |
| Otro ORM (linq2db, Dapper) | Cambiaría lo construido en IT-001 sin resolver nada que D1 no resuelva |
| Subir a .NET 11 con la versión 11 del proveedor | .NET 11 es de soporte corto. Obligaría a otra migración en 2028 y deja el ciclo de soporte largo |
| Identificador como `CHAR(36)`, el formato por omisión | Duplica el tamaño de llaves e índices y contradice ADR-004 |
| `BINARY(16)` con intercambio de bloques (`UUID_TO_BIN(x, 1)`) | El intercambio existe para los UUID versión 1. Con la versión 7 ya ordenable no aporta nada y complica leer los guiones |
| Quitar la opción de arrancar sin migrar | Las pruebas de base caída la necesitan, y el instalador gana con poder separar migración y arranque |
| Migrar solo los módulos habilitados | Contradice la regla 4: dos sucursales con distintos módulos tendrían esquemas distintos y la actualización sería condicional |

## Consecuencias

**Lo que se gana:**
- La plataforma queda en componentes con soporte hasta noviembre de 2028, en el ciclo de .NET 10.

**Lo que cuesta:**
- **Depender de una bifurcación.** Mitigación: licencia MIT, versión fija, la misma forma de uso que Pomelo, el ORM aislado en la capa de infraestructura y una condición de salida escrita.
- **Prueba de equivalencia.** Cada módulo nuevo agrega su contexto y la prueba que compara su modelo con su esquema.

**Trabajo que genera**, en la iteración 3 o antes de ella:
1. Cambiar los paquetes a la versión 10 del ORM y al proveedor de Microting; pasar la batería completa.
2. Fijar `GuidFormat=Binary16` y la prueba de orden de D3.
3. Mover la versión del servidor a la configuración compartida (D6).
4. Hacer que el ejecutor migre todos los módulos del producto (D4).
5. Implementar el modo «solo verificar» de D5 y su prueba.
6. Implementar la transacción compartida por petición de D2, con su prueba: una operación de dos módulos con evento, que se revierte completa si falla.

**Documentos actualizados al aceptarlo:**
- `estrategia-migraciones.md` §3.1;
- `arquitectura-modular.md` §8;
- el registro de decisiones, con una decisión nueva que reemplaza la elección de Pomelo de DEC-062;
- el índice de ADR.

**Fuentes de la verificación del 2026-11-30:**
- política de soporte de .NET y tabla de versiones de Entity Framework Core en el sitio de Microsoft;
- índice de versiones de NuGet para `Pomelo.EntityFrameworkCore.MySql` y `Microting.EntityFrameworkCore.MySql`, con sus dependencias y su licencia.
