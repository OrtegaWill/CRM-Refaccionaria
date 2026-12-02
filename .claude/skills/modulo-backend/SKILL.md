---
name: modulo-backend
description: Cómo se construye un módulo del servidor de la plataforma ERP + CRM (ASP.NET Core, MySQL 8, SQL directo sobre la operación), con CAT y TER como ejemplo ya revisado. Usar al crear un módulo nuevo (INV, AUT, VEN, POS…), agregar rutas, operaciones, permisos, eventos o migraciones. No usar para comandos de pruebas (ver pruebas-y-ci).
---

# Módulo del servidor

Ejemplo aprobado para copiar: `src/backend/Modulos/Catalogo` y `Modulos/Terceros`. Antes de crear un ayudante, búscalo ahí, en `Compartido/` y en `Core.Contratos`.

## Proyectos

| Proyecto | Contiene |
|---|---|
| `X.Contratos` | Permisos, eventos, `DeclaracionX` e interfaces para otros módulos. Es lo único que otro módulo puede referenciar |
| `X.Dominio` | Reglas puras, validación y `ErroresX` (todos los códigos, en un solo archivo) |
| `X.Aplicacion` | Una clase por caso de uso: `AdministrarY`, `ConsultarY` |
| `X.Api` | `XModulo : IModulo` y `RutasDeY`: leen, llaman al caso de uso y responden. Sin reglas |

Alta de un módulo, en la misma iteración:
1. Las dos listas de `Anfitrion.Sucursal/ModulosDeSucursal.cs`, la solución y las referencias de los proyectos de pruebas.
2. Dependencias según `arquitectura-modular.md` §3: `TablaDeModulos.cs`, `DeclaracionX` y `core_modulo.requiere` deben decir lo mismo.
3. El tipo de PC que lo admite (`syn_tipo_dispositivo_modulo`, DEC-095 y DEC-124). Si no está decidido, pregunta al coordinador: sin fila, solo entra Administración.

## Ruta

- `grupo.MapPost(…).ConPermiso(…).Idempotente().WithMetadata(limite)`. **Toda escritura lleva `.Idempotente()`.**
- El módulo se declara en el grupo, desde el anfitrión: no mapees rutas fuera de `MapearRutas(grupo)`.
- `RespuestasApi` lee y responde; `ParametrosDeConsulta` lee los filtros.
- PUT parcial: **campo ausente no cambia, `null` explícito borra** (`LeerConCamposAsync`). Un obligatorio no se vacía, y un `null` no se salta un permiso.

## Operación de escritura

Todo dentro de `operacion.EjecutarAsync(async ct => …)`, que es **una** transacción, en este orden:
1. Valida y junta todos los errores.
2. Comprueba que cada id recibido sea de la empresa: si es el recurso, 404; si es una referencia, 422.
3. Bloquea con `FOR UPDATE` lo que vas a cambiar y compara `version` (409).
4. Escribe, con `Origen(sesion, reloj.Ahora)` y con el id de `IGeneradorIdentificador`.
5. Bitácora con el valor anterior y el nuevo; evento si la especificación lo pide.

Devuelve `Resultado.Fallo(ErroresX.…)`, no excepciones. La llave repetida se atrapa con `RespuestasApi.EsLlaveRepetida`.

## SQL

- **`empresa_id` en todos los SELECT, UPDATE y DELETE,** y `sucursal_id` si el dato es de sucursal, aunque el id ya esté validado. Salen de la sesión, nunca del cuerpo.
- Siempre parámetros. El `ORDER BY` sale de una lista fija. `LIKE` con `EscaparLike`.
- Orden total en toda lista paginada: termina en una columna única.
- Hora con `IReloj`, truncada a milisegundos.
- Contador: fila bloqueada, nunca `MAX + 1`.

## Dinero, autorización y simulación

- `decimal`, nunca `double`. El redondeo, según la especificación.
- **La autorización se liga a todo lo que autoriza:** acción, documento, importe y solicitante. Un solo uso, y la resuelve otra persona.
- **La huella de una simulación cubre todo lo que se aplica o se decide,** también la fecha y qué queda fuera de política. Si algo cambió, se simula otra vez.
- **El costo no sale** sin `cat.costo.consultar`: ni en respuestas, errores, huellas, historial o importaciones.

## Migraciones

- `database/migrations/<módulo>/NNNN_descripcion.sql`. **Una integrada no se edita.** Convenciones en `modelo-fisico.md`.
- `BINARY(16)`, `DATETIME(3)`, `version`, columnas de origen, y nombres `uq_`, `ix_`, `fk_` y `ck_` con tabla y columnas.
- Unicidad con valores nulos: columna generada, porque en MySQL dos nulos no chocan.
- **Sin disparadores, rutinas, vistas ni eventos** (ADR-014 D4): la cuenta del instalador solo tiene privilegios sobre su base y MySQL los rechaza (L30).
- Sin datos del negocio inventados en las semillas.
- Al agregar una, sube el conteo en las pruebas que cuentan migraciones (`Esquema*Pruebas`, `PrimeraConfiguracionPruebas`): es una falla conocida de la CI.

## Segundo plano

Sin sesión: los permisos se comprueban al encolar. Se retoma tras un paro sin duplicar, y no construye el contexto de datos si no hay base configurada (L21).

## Pruebas mínimas por operación

Por HTTP, con un `EscenarioX` como el de Catálogo: caso correcto, sin permiso (403), **otra empresa (404)**, versión vieja (409), clave de idempotencia repetida, y bitácora y evento presentes solo si se confirmó. Donde haya concurrencia, varias peticiones a la vez y un solo ganador. Datos siempre ficticios.
