# SPEC-AUT-001 — Catálogo automotriz, compatibilidad y búsqueda

| | |
|---|---|
| Módulo | AUT |
| Entrega | E1 (unidades pesadas en E2) |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-CAT-001, SPEC-TER-001 |
| Decisiones | ADR-008; supuesto DEC-049 |

## 1. Objetivo

Que el vendedor encuentre la parte correcta para un vehículo concreto, por número o por vehículo, sin depender de su memoria.

## 2. Alcance

Incluye: Taxonomía vehicular; partes de referencia; aplicaciones; vínculo con conceptos; números alternos y normalización; referencias cruzadas; buscador; navegación por vehículo; ficha de parte; datos de vehículo de la unidad; importación por versiones.

No incluye: Catálogo licenciado, decodificación de número de serie y placa, partes usadas (futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-AUT-001 a 012 |
| Reglas | BR-AUT-001 a 008 |
| Historias | US-AUT-001 a 006 |
| Casos de uso | UC-AUT-01, 02 |
| Criterios de aceptación | AC-AUT-01 a 04; CP-AUT-50 a 53 |

## 4. Entidades y modelo de datos

`aut_marca_vehiculo`, `aut_modelo_vehiculo`, `aut_configuracion`, `aut_tipo_parte`, `aut_parte_referencia`, `aut_aplicacion`, `aut_vinculo_concepto`, `aut_numero_alterno`, `aut_referencia_cruzada`, `aut_regla_normalizacion`, `aut_sinonimo`, `aut_version_catalogo`, `aut_unidad_vehiculo`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Navegación | `GET /aut/vehiculos/marcas`, `/modelos?marcaId=`, `/configuraciones?modeloId=&anio=` | `cat.producto.consultar` |
| Búsqueda | `GET /aut/busqueda?q=&configuracionId=` | `cat.producto.consultar` |
| Partes por vehículo | `GET /aut/configuraciones/{id}/partes?tipoParteId=` | `cat.producto.consultar` |
| Ficha | `GET /aut/partes/{conceptoId}/ficha` | `cat.producto.consultar` |
| Aplicaciones y referencias | `GET`, `POST`, `PUT /aut/aplicaciones`, `/referencias-cruzadas`; `POST /aut/aplicaciones/{id}/revisar` | `aut.compatibilidad.revisar` |
| Versiones | `POST /aut/versiones` (paquete); `POST /{id}/activar`; `GET` | `aut.catalogo.importar` |
| Vehículo de la unidad | `GET`, `PUT /aut/unidades/{unidadId}/vehiculo` | `ter.unidad.administrar` |

## 6. Flujos

1. Normalización: mayúsculas; se quitan espacios, guiones y signos; se quitan los ceros decorativos según la regla de la marca. El valor normalizado se guarda junto al original y es el que se compara.
2. Búsqueda por texto: se normaliza la entrada; se busca en códigos, números alternos y partes de referencia; se amplía con referencias cruzadas (en ambos sentidos) y sinónimos; si hay vehículo en contexto, las partes con aplicación a él van primero.
3. Navegación: marca, modelo, año; si el tipo de parte depende del motor, el motor es obligatorio; se listan solo las partes con aplicación a la configuración.
4. Importación: el paquete se carga en tablas de la versión nueva sin tocar la activa; se valida; al activar, la versión cambia en un solo paso.
5. Compatibilidad: una parte es compatible con un vehículo solo si existe una aplicación; nunca por texto.

## 7. Validaciones

- Aplicación única por parte, configuración, posición y lado.
- Número normalizado no vacío.
- Solo una versión activa por alcance.
- Una versión con errores de validación no puede activarse.

## 8. Excepciones y recuperación

- Importación interrumpida: la versión queda incompleta e inactiva; puede reanudarse o descartarse.
- Reimportar una versión: no duplica; se identifican los registros por su llave natural.
- Sin resultados: se sugiere la navegación por vehículo y una búsqueda más amplia.
- Aplicación sin revisión: marca "verificar".

## 9. Seguridad

La revisión de aplicaciones queda en bitácora con el usuario que la marcó como revisada. El catálogo de referencia de plataforma no se edita desde una empresa.

## 10. Pruebas

Unitarias: normalización con tabla de casos por marca; ampliación por referencias cruzadas; sustitución direccional. Integración: importación completa, interrumpida y repetida; navegación con motor obligatorio; compatibilidad sin aplicación. Rendimiento: búsqueda en 1 segundo. Aceptación: AC-AUT-01 a 04. Datos: el catálogo real del cliente de validación (389 productos, 386 aplicaciones, 450 referencias cruzadas) como conjunto de prueba, sin precios.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `MarcaVehiculo`, `ModeloVehiculo`, `ConfiguracionVehicular`, `TipoParte`, `ParteReferencia`, `Aplicacion`, `VinculoConcepto`, `NumeroAlterno`, `ReferenciaCruzada`, `VersionCatalogo`, `VehiculoUnidad`; servicio de dominio `NormalizadorNumeroParte` |
| Contratos | Implementa `Catalogo.Contratos.IFuenteBusqueda` y la sección de vehículo para `Terceros.Contratos`; publica `Automotriz.Contratos.ICompatibilidad` |
| Casos de uso | `ImportarVersion`, `ActivarVersion`, `BuscarPartes`, `NavegarPorVehiculo`, `ConsultarFicha`, `RegistrarAplicacion`, `RevisarAplicacion`, `RegistrarReferenciaCruzada`, `AsignarVehiculoAUnidad` |
| Controladores | `VehiculosController`, `BusquedaController`, `PartesController`, `AplicacionesController`, `VersionesController`, `VehiculoUnidadController` |
| Migraciones | Las trece tablas; índices sobre números normalizados; reglas de normalización y sinónimos semilla |
| Interfaz | Barra de búsqueda única; selector de vehículo en cascada con vehículo en contexto; ficha de parte; pantalla de revisión de aplicaciones; asistente de importación |
| Orden | 1) normalizador y sus pruebas; 2) taxonomía; 3) partes y aplicaciones; 4) vínculos y números alternos; 5) importación por versiones; 6) búsqueda; 7) navegación; 8) ficha; 9) vehículo de la unidad |

## 12. Preguntas abiertas

1. La taxonomía marca, modelo, año y motor ¿sirve para tractocamión, remolque y muelles? El cliente de validación vende suspensión para vehículo pesado (DP-08). Puede requerir otros ejes (número de ejes, tipo de suspensión) antes de cerrar el modelo.
2. Reglas de ceros decorativos por marca: las fuentes dicen que existen y no las listan.
3. Región: se supone MX.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
