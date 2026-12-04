# Auditoría del núcleo: CORE, SYN, TER y CAT (2026-12-04)

Auditoría de solo lectura (revisor), sobre `/root/wt/TANDA-E1D/refaccionarias-platform/src/backend/Modulos`. No es la revisión de una iteración. No se compiló ni se corrieron pruebas. Rutas relativas a `Modulos/`. Se omite lo ya anotado en `docs/aceptacion/` y en `docs/huecos-pos-2026-12-03.md`; entre otras cosas, la pregunta 21 (un módulo apagado niega también las lecturas) y la 31 (la hora de BR-CORE-007).

## Hallazgos

### 1. Media: la bitácora general muestra el costo a quien no puede ver costos
- **Dónde:** `Core/Core.Aplicacion/Transversales/Bitacora.cs:90-123` devuelve `valores_anteriores` y `valores_nuevos` tal cual. `Catalogo/Catalogo.Aplicacion/Conceptos.cs:459-464` anota en la bitácora el cambio de `costoReferencia`, con su valor anterior y el nuevo.
- **Escenario:** un administrador tiene `core.bitacora.consultar` y no tiene `cat.costo.consultar`. Abre la bitácora y filtra por `entidad = cat_concepto` y `accion = costo`: ve el costo anterior y el nuevo de cada concepto. El historial del concepto sí los oculta (`Conceptos.cs:801`) y la respuesta del concepto también, así que ese criterio no se aplica en la bitácora.
- **Contra:** SPEC-CAT-001 («el costo de referencia y el margen exigen `cat.costo.consultar`»).
- **Decisión:** **sí.** O la bitácora oculta los valores de costo a quien no tiene el permiso, o se declara que `core.bitacora.consultar` lo ve todo y se dice en la especificación.

### 2. Media: el tope de intentos de activación no aguanta peticiones simultáneas
- **Dónde:** `Sincronizacion/Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs:59` y `:124-131`. `EsperandoAsync` cuenta los fallos del origen con una lectura simple, sin bloqueo ni fila que serialice. El fallo se guarda en `:70`, dentro de la misma transacción.
- **Escenario:** varias peticiones de activación del mismo origen llegan a la vez. Cada transacción ve solo los fallos ya confirmados, así que todas pasan la comprobación antes de que se confirme alguno. Ese origen prueba más de 5 códigos en la ventana de 15 minutos.
- **Contra:** SPEC-SYN-001 §7 (5 intentos fallidos por origen en 15 minutos), BR-SYN-002 y DEC-094.
- **Decisión:** no. Es un defecto: el conteo y el alta del intento deben ir serializados por origen.

### 3. Baja: el archivo de una entidad de empresa solo se ve en la sucursal que lo subió
- **Dónde:** `Core/Core.Aplicacion/Transversales/Archivos.cs:222` (descarga) y `:286` (lista por entidad) filtran por `a.sucursal_id` de la sesión. La entidad vinculada se valida por empresa (`:114` y `:238`).
- **Escenario:** en la sucursal A se adjunta un documento a un cliente (un tercero, que es de empresa, BR-TER-003) o a un concepto. Desde la sucursal B, el mismo cliente aparece sin el adjunto, y la descarga directa responde 404.
- **Contra:** BR-TER-003 y BR-CORE-001. En E1 hay una sola sucursal, así que el efecto aparece en V1.
- **Decisión:** **sí.** Hay que decir si el archivo es de la sucursal o de la entidad a la que se vincula.

### 4. Baja: «público en general» nace sin origen, sin bitácora y sin evento, y lo crea una consulta
- **Dónde:** `Terceros/Terceros.Aplicacion/Terceros.cs:188-220`. El INSERT de `:204-209` no lleva `creado_por` ni `dispositivo_id`, no escribe en la bitácora ni publica evento. Lo llaman `ConsultarTerceros.ListarAsync` (`:664`, un GET) y el contrato `PublicoEnGeneralAsync` (`:756`).
- **Escenario:** la primera vez que alguien lista los clientes de una empresa nueva, o que VEN pide el cliente genérico, se crea el tercero. En la bandeja de salida no queda nada, así que el central no sabe que existe, y la ficha no tiene origen.
- **Contra:** BR-CORE-007 y regla dura 11 (evento en la misma transacción); BR-SYN-005 cuando haya central.
- **Decisión:** no, salvo que se quiera tratar como semilla de la empresa (crearlo al dar de alta la empresa). Recomendación: crearlo en el alta de la empresa, con evento.

## Revisado sin defecto
- **Sesión:** abrir, validar, renovar y cerrar (`CasosDeUsoDeSesion.cs`). La renovación cierra la sesión si el token se reutiliza o si cambia la terminal, y el tope de la sesión no se mueve. El canal comprueba en cada petición que la terminal sea la de la sesión y siga activa (`Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs:76-95`).
- **Autorizaciones** (`Transversales/Autorizaciones.cs`): están ligadas a la acción, el documento, el valor, la unidad y el solicitante. Se consumen una sola vez, con una actualización condicionada. Hay una sola solicitud pendiente, garantizada por un índice único. La autoautorización depende del parámetro y queda marcada. Las credenciales de un tercero cuentan para el bloqueo. El evento se publica en la misma transacción. La solicitud reservada no expone su valor.
- **Folios** (`Folios.cs`): se bloquea la serie y el avance va dentro de la transacción del documento. Que `siguiente` pueda adelantarse lo permite SPEC-CORE-002 §6.
- **Bandeja de salida** (`BandejaDeSalida.cs`): la secuencia se asigna por sucursal al confirmar, y el contador se toma siempre en el mismo orden.
- **Roles y asignaciones:** hay control de escalada al crear, editar y copiar un rol, y al asignarlo. Los permisos de administración exigen alcance de empresa.
- **TER:** las altas usan la clave de idempotencia. Los duplicados por identificador fiscal se resuelven con un índice. Las condiciones exigen permiso propio y motivo, y quedan en la bitácora. El historial respeta el permiso de cada sección.
- **CAT:**
  - Un precio bajo el costo exige autorización, tanto en la captura individual como en el cambio masivo. La importación lo rechaza.
  - La vigencia se bloquea con `FOR UPDATE` y está protegida por un índice.
  - Precio y costo quedan en la bitácora y publican su evento.
