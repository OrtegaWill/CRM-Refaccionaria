# Arquitectura del núcleo (CORE)

Fase 3 — 2026-11-29 — Estado: PROPUESTO

## 1. Qué es y qué no es

El núcleo ofrece a todos los módulos lo que cualquier empresa necesita sin importar su giro. Criterio de pertenencia (de la Fase 1): algo va al núcleo solo si lo usan al menos dos módulos **y** no menciona productos, vehículos, órdenes ni documentos comerciales.

| Pertenece al núcleo | No pertenece |
|---|---|
| Organización, empresa, sucursal | Almacenes (INV), cajas (POS), bahías (TAL) |
| Usuarios, sesiones, roles, permisos | Técnicos y vendedores como catálogo (TAL, VEN) |
| Autorización de excepciones | La regla que decide cuándo algo es excepción (cada módulo) |
| Bitácora | El historial de estados de una orden (TAL) |
| Parámetros y su jerarquía | Los parámetros concretos (los declara cada módulo) |
| Series de folios | El formato de un documento |
| Catálogos generales: moneda, forma de pago, divisiones territoriales, motivos | Unidades de medida, marcas, categorías (CAT) |
| Archivos adjuntos | El significado del archivo (foto de recepción, firma de entrega) |
| Avisos | Qué se avisa y a quién (cada módulo) |
| Registro y habilitación de módulos, licencia | — |
| Tareas programadas, idempotencia, reloj, identificadores | — |

Prueba automática asociada: en el código y en las tablas con prefijo `core_` no aparece ninguna de las palabras de una lista prohibida (producto, venta, vehículo, parte, orden de servicio, factura) (NFR-MAN-02).

## 2. Servicios que el núcleo ofrece

| Servicio | Contrato (descripción) | Lo usan |
|---|---|---|
| Contexto de operación | Organización, empresa, sucursal, usuario, dispositivo y momento de la petición en curso | Todos |
| Permisos | "¿El usuario puede hacer esta operación en esta sucursal? ¿Con qué límite?" | Todos |
| Autorizaciones | Solicitar una autorización para una acción y un documento; consultar si está aprobada | VEN, POS, INV, COM, FIN, TAL |
| Bitácora | Registrar un hecho con valores anterior y nuevo; el registro automático cubre altas y cambios | Todos |
| Parámetros | Leer el valor vigente de un parámetro para el contexto | Todos |
| Folios | Obtener el siguiente folio de una serie dentro de la transacción en curso | VEN, POS, COM, INV, TAL, FIS |
| Archivos | Guardar un archivo y vincularlo a una entidad; consultar los de una entidad | TER, CAT, TAL, FIS, COM |
| Avisos | Publicar un aviso para un usuario o un rol | Todos |
| Módulos | "¿Está habilitado el módulo X en este contexto?" | Todos, para las integraciones opcionales |
| Tareas programadas | Registrar una tarea periódica | INV, VEN, FIN, FIS, CRM, SYN |
| Idempotencia | Registrar y consultar el resultado de una clave de idempotencia | Todas las operaciones de escritura |
| Eventos | Publicar un evento dentro de la transacción en curso | Todos |

## 3. Canal de peticiones

Cada petición pasa, en este orden, por:

1. Correlación: se asigna un identificador para los registros técnicos.
2. Dispositivo: se valida el token de la terminal (SYN).
3. Usuario: se valida el token de sesión.
4. Contexto: se determina empresa y sucursal desde la sesión (BR-CORE-002).
5. Módulo: se verifica que el módulo de la ruta esté habilitado.
6. Tipo de terminal: se verifica que admita el módulo.
7. Permiso: se verifica la operación.
8. Idempotencia: si la clave ya tiene resultado, se devuelve sin ejecutar.
9. Caso de uso, dentro de una transacción.
10. Bitácora y eventos, en la misma transacción.

## 4. Autorización de excepciones

```mermaid
sequenceDiagram
    participant U as Usuario
    participant M as Módulo (por ejemplo, ventas)
    participant C as Núcleo: autorizaciones
    participant A as Autorizador
    U->>M: Acción fuera de su límite
    M->>C: Solicitar autorización (acción, documento, valor, motivo)
    C-->>U: Se requiere autorización
    A->>C: Aprueba con sus credenciales (en la terminal o desde su sesión)
    C->>C: Valida: permiso, límite, que no sea el solicitante
    C-->>M: Autorización aprobada (identificador)
    M->>M: Ejecuta la acción y guarda el identificador de la autorización
```

Una autorización sirve para una sola acción sobre un solo documento y vence a los pocos minutos si no se usa (parámetro).

## 5. Parámetros

- Cada módulo declara sus parámetros: clave, tipo, valor por defecto, rango y nivel más bajo en que admite excepción (organización, empresa o sucursal).
- El valor vigente se resuelve de la sucursal hacia arriba (BR-CORE-013).
- Todo cambio queda en bitácora. En V1 los cambios se publican como versión completa (FR-CORE-020).

Ejemplos de parámetros que declaran los módulos: vigencia de cotización en días (VEN), permitir venta en negativo (INV), tolerancia de diferencia de caja (POS), revisión de calidad independiente (TAL), minutos de bloqueo por inactividad (CORE).

## 6. Folios

Una serie pertenece a una sucursal y a un tipo de documento. El siguiente número se obtiene bloqueando la fila de la serie dentro de la transacción del documento: si la transacción falla, el número no se consume y no quedan huecos. El folio legible es distinto del identificador global (BR-CORE-006).

## 7. Archivos

Los archivos se guardan en el sistema de archivos del servidor de la sucursal, con nombre derivado de su contenido; la base guarda los metadatos y el vínculo con la entidad. No se sobrescriben. Entran en el respaldo. En V1 los archivos que el nivel central necesita (por ejemplo, la galería de un presupuesto para aprobación remota) se suben bajo demanda.

## 8. Lo que queda fuera de E1 y E2

Licenciamiento (FR-CORE-019, pendiente DP-27), configuración publicada por versiones (FR-CORE-020) y avisos por canales externos. La estructura para los tres existe desde E1: registro de módulos, bitácora de parámetros y servicio de avisos con canal interno.
