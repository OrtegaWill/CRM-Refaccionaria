# Control de cambios y versionamiento

Fase 5 — 2026-11-29 — Estado: PROPUESTO

## 1. Para qué

Poder cambiar requisitos, arquitectura, datos, API y funcionalidades sin que los documentos, el código y las pruebas dejen de coincidir. El cambio es normal; lo que no se admite es el cambio sin registro.

## 2. Qué está bajo control

| Elemento | Desde cuándo | Quién aprueba un cambio |
|---|---|---|
| Decisiones de negocio (DEC) | Siempre | Dueño del producto |
| Requisitos, reglas, casos de uso, criterios | Desde la aprobación del SRS | Dueño del producto |
| ADR aceptados y documentos de arquitectura | Desde su aceptación | Dueño del producto y responsable técnico |
| Modelo de datos | Desde su aprobación | Responsable técnico; dueño del producto si cambia una regla |
| Contratos de API y eventos | Desde que una especificación que los contiene se aprueba | Responsable técnico; dueño del producto si cambia el comportamiento visible |
| Especificaciones aprobadas | Desde su aprobación | Dueño del producto |
| Código en la rama principal | Siempre | Revisor y aprobador |
| Esquema de base de datos | Siempre | Por migración, dentro de una iteración |

Lo que está en borrador se edita libremente; lo aprobado, solo por solicitud de cambio.

## 3. Proceso

```mermaid
flowchart TD
    A[Solicitud de cambio SC] --> B[Análisis de impacto]
    B --> C{¿Qué cambia?}
    C -- Solo redacción, sin cambio de significado --> D[Corrección directa con nota de versión]
    C -- Requisito, regla o alcance --> E[Decide el dueño del producto]
    C -- Arquitectura, datos o contrato --> F[Decide el responsable técnico; el dueño si afecta comportamiento]
    E --> G{¿Aprobado?}
    F --> G
    G -- No --> H[Se registra el rechazo y su motivo]
    G -- Sí --> I[Registrar DEC o ADR nuevo]
    I --> J[Actualizar documentos de arriba hacia abajo]
    J --> K[Ajustar pruebas]
    K --> L[Ajustar código y, si aplica, migrar datos]
    L --> M[Regenerar la matriz de trazabilidad]
    M --> N[Cerrar la solicitud]
```

Plantilla de la solicitud: `plantillas.md` §5.

### Análisis de impacto

Se recorre la cadena de trazabilidad desde el elemento que cambia, en ambos sentidos, usando `09-testing/matriz-trazabilidad.md`:

| Si cambia | Se revisa |
|---|---|
| Una decisión (DEC) o un supuesto de trabajo | La columna "Qué se revisa" del registro de decisiones; requisitos y reglas que la citan |
| Un requisito | Sus reglas, casos de uso, criterios, historias, especificaciones, pruebas; el código si ya existe |
| Una regla de negocio | Requisitos que la citan; criterios; validaciones de las especificaciones; mensajes de error con su código; pruebas |
| Un ADR | Documentos de arquitectura; especificaciones que lo citan; pruebas de arquitectura |
| Una tabla o columna | Diccionario; especificaciones; migración; datos existentes; eventos que la exponen |
| Una operación de API | Catálogo; especificación; aplicación web; pruebas de contrato; otros módulos o sistemas que la usan |
| Un evento | Versión del tipo; módulos que lo escuchan; central; sucursales con versión anterior |
| Un contrato entre módulos | La especificación de cada módulo que lo usa |

### Orden de actualización

Siempre de arriba hacia abajo en la jerarquía (`metodologia-sdd.md` §2): decisión → requisito y regla → caso de uso y criterio → historia → especificación → prueba → código. Nunca se cambia primero el código y después se "ajusta el documento", salvo la corrección de un defecto, que no cambia la especificación.

## 4. Casos particulares

| Caso | Tratamiento |
|---|---|
| **El dueño corrige un supuesto de trabajo** (DEC-035 a DEC-055) | Es el cambio más probable en este expediente. Se registra la decisión nueva con estado CONFIRMADO, que reemplaza al supuesto; se aplica el análisis de impacto. Si el supuesto se confirma tal cual, solo cambia su estado y el de lo que depende de él |
| **Llega un documento faltante** (FRD, backlog, propuesta, especificaciones previas) | Se inventaría como fuente nueva; se compara contra requisitos y reglas; cada diferencia es una solicitud de cambio o una contradicción nueva en la matriz. No reemplaza automáticamente lo escrito aquí |
| **Respuesta del negocio a una pregunta abierta** | Se registra como decisión; el requisito pasa de PENDIENTE a CONFIRMADO; se cierra la pregunta en la especificación |
| **Duda durante la construcción** | Solicitud de cambio urgente; la historia se detiene; el resto de la iteración sigue |
| **Defecto** | No es un cambio: el código se corrige para cumplir la especificación. Si el defecto revela que la especificación estaba mal, entonces sí es un cambio |
| **Cambio a algo ya en producción** | El análisis de impacto incluye datos existentes, compatibilidad con sucursales no actualizadas y plan de vuelta atrás |
| **Cambio de un ADR aceptado** | No se edita: se escribe un ADR nuevo que lo reemplaza y el anterior queda como "Reemplazado" |
| **Petición fuera del alcance de la entrega** | Va al backlog con su entrega propuesta; no entra a la iteración en curso |

## 5. Versionamiento

### Documentos

- Cada documento aprobado lleva versión `mayor.menor` y fecha en su encabezado.
- **Menor**: precisión o corrección que no cambia significado. **Mayor**: cambio de significado, por solicitud de cambio.
- El historial vive en el control de versiones del repositorio; el mensaje de cada cambio cita la solicitud (`SC-nnn`).
- Los identificadores (FR, BR, US, AC, SPEC, ADR, DEC) **no se reutilizan ni se renumeran**. Un elemento retirado conserva su identificador con estado OBSOLETO o DESCARTADO y la referencia a quien lo reemplaza.

### Producto

Versión `mayor.menor.corrección`:

| Parte | Cambia cuando |
|---|---|
| Mayor | Cambio incompatible para quien opera o integra: contrato de API retirado, evento sin compatibilidad, migración que exige intervención |
| Menor | Funcionalidad nueva compatible; cada entrega (E1, E2, V1) sube al menos la menor |
| Corrección | Arreglo sin funcionalidad nueva ni cambio de esquema que rompa |

La versión es visible en la aplicación y viaja en cada evento.

### API

- Versión mayor en la ruta (`/api/v1`).
- Agregar campos opcionales u operaciones no cambia la versión.
- Quitar o cambiar el significado de algo exige versión nueva; la anterior se mantiene durante un periodo anunciado.

### Eventos

- Cada tipo de evento tiene su versión.
- Agregar un campo opcional no cambia la versión.
- Otro cambio crea una versión nueva; el central acepta la actual y la anterior (NFR-ACT-02).

### Base de datos

Las migraciones son la versión del esquema (`05-data-model/estrategia-migraciones.md`). Cada versión del producto declara la versión de esquema de cada módulo.

### Código

- Rama principal siempre liberable.
- Un cambio por tarea, con el identificador de tarea y de especificación en su mensaje.
- Etiqueta por versión liberada.
- Los cambios se integran solo con todas las pruebas automáticas en verde y la lista del revisor sin fallos.

## 6. Registro

| Qué | Dónde |
|---|---|
| Solicitudes de cambio | `docs/00-governance/cambios/SC-nnn.md` (la carpeta se crea con la primera solicitud) |
| Decisiones de negocio | `docs/00-governance/registro-decisiones.md` |
| Decisiones de arquitectura | `docs/04-architecture/adr/` |
| Historial de cada documento | Control de versiones |
| Notas de cada versión del producto | Archivo de cambios en la raíz del repositorio de código, a partir de la primera versión |

## 7. Lo que el proceso no debe ser

Un obstáculo para corregir erratas o para mejorar la redacción de un borrador. La regla de proporcionalidad: el trámite de un cambio debe costar menos que el daño de no registrarlo. Una corrección de redacción se hace y se anota; un cambio de regla de negocio se analiza y se aprueba.
