# Auditoría de actualización: paquete de f99e1f3d a main (5 dic 2026)

Auditoría solo por lectura: sin compilar, sin pruebas y sin ejecutar ninguna actualización. Rutas relativas a `refaccionarias-platform/`.

## Resultado

No se encontró ningún defecto demostrable que haga perder datos o deje la instalación a medias. No se propone corrección.
Es un resultado por lectura: la actualización de una base con datos desde f99e1f3d queda **no verificada** en ejecución.

## Migraciones en main desde f99e1f3d

Las tres son archivos nuevos; no se modificó ni se borró ningún guion anterior. En cada módulo el número sigue al último existente.

| Guion | Con datos existentes |
|---|---|
| `database/migrations/aut/0003_cambios_pendientes_de_version.sql` | Tabla nueva, sin llenado. Una versión cargada antes ya aplicó lo no versionado; al activarla no hay pendientes. |
| `database/migrations/fin/0003_saldos_iniciales.sql:6-10` | Las filas previas tienen `documento_venta_id` no nulo y toman `origen_tipo = 'ven.documento'`: cumplen las dos restricciones nuevas. Lo demás son tablas nuevas. |
| `database/migrations/fin/0004_operacion_de_reversa_de_la_carga.sql` | Columna nula con llave única: las filas previas quedan en nulo y no chocan. |

## Ramas en curso

- `iter/IT-293-fin-reversa-simultanea` (fa431e73), `fin/0005`: tabla nueva sin llenado, ordenada después de `fin/0004`. La tabla está declarada en `TablasDeFinanzas.cs` y en `VerificacionDeDatos.cs`. Las reversas anteriores se siguen reconociendo por la carga y las partidas (`SaldosIniciales.cs`, `RepetidaAsync`).
- Ramas de CRM (IT-310, IT-318, IT-326): sus worktrees no tienen ningún guion en `database/migrations/crm/` aparte de `0001`.
- Ninguna otra rama revisada agrega un guion que falte en main.

## Privilegios, permisos y configuración

- Cuentas de base: `migrar` aplica los guiones y después concede privilegios y registra permisos (`MigracionesAlArrancar.cs:80-83`). Incluye el `UPDATE` nuevo sobre `aut_sinonimo` y la tabla `aut_version_pendiente` (`TablasDeAutomotriz.cs:23,29`). No requiere GRANT manual.
- Vuelta atrás: la convergencia de la versión anterior no intenta revocar sobre tablas que ya no existen (`ConcesionDePrivilegios.cs:107`).
- Configuración: no se encontraron cambios en archivos `appsettings` ni parámetros nuevos del instalador en el diff desde f99e1f3d.
- Instalador: si la actualización falla y no puede volcar la base antes de volver atrás, el servicio queda detenido a propósito (DEC-214, punto 4), con la marca puesta y el remedio en el mensaje.

## Pasos manuales (no son defectos)

1. El paquete de main debe llevar un número de versión distinto al instalado; con el mismo número y otro contenido el instalador se niega sin cambiar nada (`instalador/linux/instalar.sh:152`).
2. `fin.saldo_inicial.cargar` y `fin.saldo_inicial.autorizar_reversa` nacen solo en el rol semilla de administrador de empresa (`DeclaracionFinanzas.cs:62-63`). Otros roles se asignan a mano.
3. Antes de la primera reversa de saldos iniciales hay que capturar un motivo del tipo `reversaSaldoInicial`; no trae semilla (`TiposDeMotivoDeFinanzas.cs:11`; `fin/0003`, líneas 1-3).

## Recomendado antes de entregar

Una corrida real: instalar el paquete de f99e1f3d, capturar un documento a crédito y una versión de catálogo validada sin activar, actualizar a main en Linux y en Windows, y forzar una falla para comprobar la vuelta atrás.
