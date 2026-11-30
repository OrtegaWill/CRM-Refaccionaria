# SPEC-TER-001 — Terceros y unidades del cliente

| | |
|---|---|
| Módulo | TER |
| Entrega | E1 (cambio de propietario en E2) |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-CORE-001, SPEC-CORE-002 |
| Decisiones | ADR-008; supuestos DEC-052, DEC-054 |

## 1. Objetivo

Tener una sola ficha por persona o empresa, usada por ventas, compras, finanzas, CRM y taller, y conocer las unidades que se le atienden.

## 2. Alcance

Incluye: Tercero con roles; contactos; direcciones; identificación fiscal básica; clasificación; condiciones de cliente y de proveedor; advertencia de duplicados; inactivar y bloquear; documentos; cliente público en general; unidades y su historial de propietarios; vista única.

No incluye: Fusión de duplicados (V1); crédito (SPEC-FIN-001); datos fiscales para CFDI (SPEC-FIS-001); datos de vehículo (SPEC-AUT-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TER-001 a 013 |
| Reglas | BR-TER-001 a 005 |
| Historias | US-TER-001 a 006 |
| Casos de uso | UC-TER-01, 02, 04, 05 |
| Criterios de aceptación | AC-TER-01, 02; CP-TER-50 a 53 |

## 4. Entidades y modelo de datos

`ter_tercero`, `ter_tercero_rol`, `ter_contacto`, `ter_direccion`, `ter_clasificacion`, `ter_condicion_cliente`, `ter_condicion_proveedor`, `ter_tipo_unidad`, `ter_unidad`, `ter_unidad_propietario`. Diccionario de datos §2 y §3. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Terceros | `GET /ter/terceros?q=&rol=`, `POST`, `PUT`; `POST /{id}/roles`, `/inactivar`, `/bloquear` | `ter.tercero.crear`, `ter.tercero.editar` |
| Duplicados | `POST /ter/terceros/buscar-duplicados` | `ter.tercero.crear` |
| Contactos y direcciones | `GET`, `POST`, `PUT`, `DELETE` lógico | `ter.tercero.editar` |
| Condiciones | `GET`, `PUT /ter/terceros/{id}/condiciones` | `ter.tercero.condiciones` |
| Vista única | `GET /ter/terceros/{id}/historial` | `ter.tercero.crear` más el permiso de cada sección |
| Unidades | `GET /ter/unidades?identificador=&clienteId=`, `POST`, `PUT`; `POST /{id}/cambiar-propietario` | `ter.unidad.administrar` |

## 6. Flujos

1. Alta: antes de guardar se buscan coincidencias por identificador fiscal exacto, teléfono exacto y nombre parecido; si hay, se muestran y el usuario elige usar la ficha existente (agregándole el rol) o confirmar que es otra.
2. Alta rápida de mostrador: nombre y teléfono bastan; la ficha queda marcada como incompleta.
3. Vista única: TER compone la respuesta pidiendo a cada módulo habilitado su sección por un contrato común (`ISeccionHistorialTercero`); un módulo ausente no aporta sección.
4. Cambio de propietario: se cierra la vigencia del propietario actual y se abre la del nuevo; las órdenes anteriores conservan su cliente original.

## 7. Validaciones

- Identificador fiscal único por empresa, salvo los genéricos.
- Un tercero con operaciones no se elimina.
- Un solo contacto principal.
- Vigencia del descuento coherente; porcentaje y tope dentro de rango.
- Identificador de unidad único por empresa y tipo.
- Un solo propietario vigente por unidad.

## 8. Excepciones y recuperación

- Dos altas simultáneas del mismo identificador fiscal: la segunda recibe conflicto y la ficha existente.
- Tercero bloqueado para ventas: las ventas a crédito y de contado a su nombre se rechazan con el motivo; el público en general no puede bloquearse.
- Unidad registrada a nombre de otro cliente: se ofrece el cambio de propietario.

## 9. Seguridad

Condiciones comerciales solo con `ter.tercero.condiciones`. Datos personales marcados en el diccionario. El consentimiento de comunicaciones se guarda por contacto.

## 10. Pruebas

Integración: tercero con dos roles; duplicado por identificador fiscal; alta rápida; vista única con y sin módulos; cambio de propietario. Aceptación: AC-TER-01, 02.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Tercero`, `RolTercero`, `Contacto`, `Direccion`, `CondicionCliente`, `CondicionProveedor`, `TipoUnidad`, `Unidad`, `PropietarioUnidad` |
| Contratos | `Terceros.Contratos.ITerceros`, `IUnidades`, `ISeccionHistorialTercero` (la implementan VEN, FIN, FIS, CRM, TAL) |
| Casos de uso | `RegistrarTercero`, `BuscarDuplicados`, `AgregarRol`, `EditarCondiciones`, `InactivarTercero`, `RegistrarUnidad`, `CambiarPropietario`, `ConsultarHistorial` |
| Controladores | `TercerosController`, `ContactosController`, `DireccionesController`, `CondicionesController`, `UnidadesController` |
| Eventos | `ter.tercero.creado`, `.actualizado`; `ter.unidad.propietario_cambiado` |
| Migraciones | Las diez tablas; clasificaciones y tipos de unidad semilla; público en general por empresa |
| Interfaz | Buscador y ficha del tercero con pestañas; alta rápida desde venta y recepción; aviso de duplicados; ficha de unidad; línea de tiempo |
| Orden | 1) tercero y roles; 2) duplicados; 3) contactos y direcciones; 4) condiciones; 5) unidades; 6) vista única; 7) importación de terceros |

## 12. Preguntas abiertas

1. Clasificaciones de cliente del negocio.
2. Tipos de unidad que atiende el cliente de validación (DP-08).
3. Criterio de nombre parecido: se propone comparación sin acentos ni mayúsculas con tolerancia a una diferencia.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
