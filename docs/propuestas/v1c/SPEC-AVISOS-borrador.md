# SPEC-CORE-003 — Avisos (bandeja dentro de la aplicación)

| | |
|---|---|
| Módulo | CORE |
| Entrega | V1-c |
| Estado | **Borrador** (DEC-237; para aprobación de Ortega el 9 u 11 de diciembre). Amplía SPEC-CORE-002 §5 «Avisos» |
| Depende de | SPEC-CORE-001, SPEC-CORE-002 |
| Decisiones | DEC-209 (D17), DEC-204; supuestos sin confirmar en `dudas-negocio.md` |

## 1. Objetivo

Que cada módulo avise a una persona o a un rol dentro de la aplicación, sin que el módulo conozca a quién ni cómo se muestra, y que nada importante dependa de que alguien abra una pantalla concreta.

## 2. Alcance

Incluye: tabla `core_aviso`; contrato `IAvisos` para publicar; bandeja del usuario con contador; marcar como leído; avisos dirigidos a un usuario o a un rol de una sucursal; avisos con enlace a la pantalla de origen; purga de los leídos viejos; reglas para que no se repitan.

No incluye: correo, mensajería y notificaciones externas (V2, integración; FR-CORE-017); preferencias por canal; avisos entre sucursales o desde el central (V2); respuesta o conversación dentro del aviso; reglas de qué avisa cada módulo (las define la especificación de ese módulo; CRM en SPEC-CRM-002).

El núcleo no conoce el giro: el aviso es genérico (tipo, título, mensaje, enlace); nada automotriz, fiscal ni de taller.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CORE-017, FR-CORE-022 |
| Reglas | BR-CORE-001, 002, 003 |
| Historias | US-CORE-013 (matriz de trazabilidad) |
| Casos de uso | UC-CORE-08 |
| Criterios de aceptación | CP-CORE-58; por escribir AC-CORE-10 y 11 (propuesta) |

## 4. Entidades y modelo de datos

`core_aviso` ya existe como tabla (`core/0005`, sin rutas ni contrato). Se revisa contra esta propuesta antes de programar (T1).

| Columna | Tipo y nota |
|---|---|
| `id`, `empresa_id`, `sucursal_id` | De la sesión o de la tarea que publica |
| `tipo` | Código del módulo y asunto, por ejemplo `crm.tarea.vencida` (opaco para CORE) |
| `titulo` (≤ 120), `mensaje` (≤ 500) | Texto ya redactado por el módulo |
| `destino_usuario_id` | NULL si va a un rol |
| `destino_rol` | NULL si va a un usuario; exactamente uno de los dos (CHECK) |
| `enlace_tipo`, `enlace_id` | Opcional; el módulo de origen sabe abrirlo. Opaco para CORE |
| `clave_unica` | `VARCHAR(160)`, evita duplicar el mismo aviso; única por empresa (los nulos no chocan) |
| `severidad` | `info`, `atencion`, `critica` (N2) |
| `creado_en`, `vence_en` | `vence_en` NULL = no caduca (N4) |

Lectura por persona: `core_aviso_lectura` (`aviso_id`, `usuario_id`, `leido_en`), porque un aviso a un rol lo lee cada usuario por separado. Solo inserta. Un aviso a usuario, igual, para un solo camino.

Privilegios: `core_aviso` `Leer | Insertar`; `core_aviso_lectura` `Leer | Insertar`; el borrado por purga lo hace solo la cuenta de mantenimiento (T3).

## 5. Contratos

Base `/api/v1/core`.

| Operación | Ruta | Permiso |
|---|---|---|
| Listar mis avisos | `GET /avisos?leido&severidad&pagina&tamano` | Sesión (los propios y los de mis roles en mi sucursal) |
| Contador | `GET /avisos/resumen` → `{ noLeidos, criticosNoLeidos }` | Sesión |
| Marcar leído | `POST /avisos/{id}/leer` (204) | Sesión |
| Marcar todos | `POST /avisos/leer-todos` (204) | Sesión |

Elemento: `{ id, tipo, titulo, mensaje, severidad, creadoEn, leido, enlace: { tipo, id }|null }`. No hay `POST` público: solo los módulos publican, por el contrato interno.

**Contrato interno (`Core.Contratos`, nuevo):**

```csharp
record PublicarAviso(Guid EmpresaId, Guid SucursalId, string Tipo, string Titulo, string Mensaje,
    Guid? UsuarioId, string? Rol, string? Severidad, string? EnlaceTipo, Guid? EnlaceId,
    string? ClaveUnica, DateTimeOffset? VenceEn);
interface IAvisos { Task PublicarAsync(PublicarAviso aviso, CancellationToken ct); }
```

Recibe empresa y sucursal como datos (también lo llama la tarea programada, sin sesión). Publicar con la misma `ClaveUnica` es un éxito sin efecto (idempotencia). Publica en la misma transacción que el hecho que lo causa cuando existe una (regla 11); si el módulo origen está fuera de una transacción, usa la clave única.

**Errores:** 404 `core.no_existe` (aviso ajeno o inexistente, sin revelar); 422 `core.datos_invalidos` en la publicación (destino ausente o doble, texto largo).

## 6. Flujos

1. Un módulo (por ejemplo CRM al vencer una tarea) llama `IAvisos.PublicarAsync`. Se inserta `core_aviso` y se publica `core.aviso.publicado` (versión 1, cuerpo completo).
2. El usuario abre la aplicación; el contador sale de `GET /avisos/resumen`. En V1 el contador se refresca al abrir y al cambiar de pantalla; no hay empuje en tiempo real (N3).
3. Al abrir un aviso se marca leído y se navega al enlace; si el usuario ya no tiene permiso en el destino, ve el aviso sin enlace.
4. Un aviso a un rol llega a todos los usuarios activos de esa sucursal con el rol, evaluado al **leer**, no al publicar (el que entra después también lo ve mientras no caduque).
5. Purga: tarea programada `core.avisos.purgar` borra los leídos por todos sus destinatarios con más de N días y los caducados (N4). Registra su resultado con `ITareasProgramadas`.

## 7. Validaciones

| Validación | Respuesta |
|---|---|
| Exactamente un destino: usuario o rol | 422 `core.datos_invalidos` |
| Usuario o rol inexistente en la sucursal | El aviso se guarda y nadie lo ve; se registra en bitácora de la tarea (no falla el hecho de negocio que avisa) |
| Título o mensaje vacío o largo | 422 |
| Módulo emisor deshabilitado | Se siguen mostrando los ya publicados (DEC-204); no se publican nuevos |

## 8. Excepciones y recuperación

- Repetición del hecho de origen: `clave_unica` evita el aviso doble.
- Falla de la inserción del aviso: no debe deshacer la operación de negocio que avisa (N5); queda en el registro de la tarea o la bitácora y se reintenta cuando el aviso nace de una tarea programada.
- Concurrencia al marcar leído: la inserción de lectura es idempotente (clave `aviso_id`, `usuario_id`).
- Volumen: la lista pagina; índice por `empresa_id, destino_usuario_id, creado_en`.

## 9. Seguridad

- Cada usuario lee solo sus avisos y los de sus roles; el filtro por empresa y sucursal va en todo `SELECT` (BR-CORE-001, 002). Ajeno: 404.
- No viajan datos sensibles en el texto: sin costos, márgenes, datos fiscales ni personales completos; el aviso nombra el hecho y enlaza (N6).
- Sin permiso propio para leer los propios; publicar solo por contrato interno, nunca por ruta.
- Bitácora: solo la purga y las fallas de publicación; leer no se registra.

## 10. Pruebas

| Nivel | Casos propuestos |
|---|---|
| Integración | Publicar a usuario y a rol; `clave_unica` no duplica; ajeno es 404; aislamiento por empresa y sucursal; leído por persona en un aviso de rol; purga conserva lo no leído |
| Contrato | Rutas, objetos y errores con literales propios |
| Aceptación | AC-CORE-10 la tarea vencida llega a la bandeja una sola vez; AC-CORE-11 un aviso a rol lo ven todos los del rol y se marca leído por separado |
| Interfaz | Campana con contador, lista, teclado completo |
| Mutaciones | En el aislamiento y en la unicidad por clave |

## 11. Plan técnico

- **Entidades:** `Aviso`, `LecturaDeAviso`. **Contrato:** `Core.Contratos.IAvisos`. **Casos de uso:** `PublicarAviso`, `ListarAvisos`, `ResumenDeAvisos`, `MarcarLeido`, `PurgarAvisos`. **Rutas:** grupo `Avisos` (DEC-067).
- **Migración:** `core/00nn` (siguiente libre) que ajusta `core_aviso` y crea `core_aviso_lectura`; archivo compartido: un solo programador.
- **Interfaz:** campana con contador en el encabezado, bandeja y marcado; sin tipos de aviso propios en CORE.
- **Archivos de otros módulos:** CRM (SPEC-CRM-002 §6.7) consume `IAvisos`; los demás módulos lo adoptan con su propia especificación, no en esta.
- **Orden:** 1) migración y contrato; 2) rutas de lectura; 3) interfaz; 4) purga; 5) primer consumidor (CRM).
- **Clasificación:** compleja (contrato entre módulos, aislamiento y destinatarios por rol).

## 12. Preguntas abiertas

En `dudas-negocio.md`: A1 a A6 (negocio) y T1 a T3 (técnicas).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | — | Pendiente (borrador) |
