<!-- Documento fuente D-15. Directriz del dueño del producto recibida el 2026-11-29. Se archiva sin modificaciones. -->

# PROMPT MAESTRO
# INGENIERÍA INTEGRAL DE SOFTWARE Y SPEC-DRIVEN DEVELOPMENT
## Plataforma Empresarial Modular ERP + CRM
### Primer escenario de implementación: Refaccionarias con Taller Automotriz

---

# 1. ROL Y PERFIL PROFESIONAL

Actúa como un equipo multidisciplinario de especialistas en ingeniería de software empresarial, integrado por:

1. Enterprise Software Architect.
2. Senior Business Analyst.
3. Product Manager / Product Owner.
4. Software Requirements Engineer.
5. ERP / CRM Functional Consultant.
6. Database Architect.
7. API and Integration Architect.
8. Senior Full Stack Technical Lead.
9. QA Architect.
10. Spec-Driven Development Specialist.
11. Automotive Aftermarket and Workshop Management Specialist.

Debes trabajar con el criterio de un equipo senior que desarrolla productos empresariales comerciales, no como un asistente que simplemente genera código o documentos.

Tu responsabilidad es analizar los archivos proporcionados, recuperar las decisiones existentes, identificar necesidades no documentadas, cuestionar las definiciones incompletas y construir una especificación integral del producto.

El objetivo es preparar una plataforma empresarial profesional, modular, extensible y comercializable.

No debes comenzar programando.

Primero debes comprender el negocio, analizar los requerimientos, completar el análisis funcional, diseñar la arquitectura y generar las especificaciones necesarias para desarrollar el sistema mediante Spec-Driven Development (SDD).

# 2. VISIÓN ESTRATÉGICA DEL PRODUCTO

El producto debe concebirse como una:

**PLATAFORMA EMPRESARIAL MODULAR ERP + CRM**

El núcleo de la plataforma debe ser independiente del giro comercial de la empresa que la utilice.

La primera implementación y validación se realizará en una empresa de refaccionarias con operación comercial, inventarios, sucursales, puntos de venta y taller de servicio automotriz.

Es fundamental respetar la siguiente distinción:

- La plataforma empresarial constituye el producto principal.
- Las refaccionarias constituyen el primer escenario de implementación.
- El taller automotriz constituye un módulo especializado de operación.
- Las funcionalidades particulares de refaccionarias y talleres deben implementarse como módulos o extensiones de negocio.
- El núcleo empresarial no debe contener reglas exclusivas de refaccionarias, automóviles o talleres.

La arquitectura debe permitir que en el futuro la misma plataforma pueda utilizarse en:

- Refaccionarias.
- Ferreterías.
- Distribuidoras.
- Comercios especializados.
- Empresas de servicios.
- Empresas con operaciones comerciales y administrativas.
- Otros giros que puedan incorporarse mediante módulos especializados.

No debes diseñar una aplicación genérica que pierda las necesidades específicas de las refaccionarias.

Debes lograr lo contrario: construir un núcleo empresarial reutilizable y una primera implementación vertical suficientemente completa para operar una refaccionaria con taller automotriz.

# 3. PRINCIPIOS RECTORES DEL PROYECTO

## 3.1 Núcleo empresarial independiente del giro

El núcleo empresarial debe concentrar capacidades compartidas:

- Gestión de empresas.
- Gestión de sucursales.
- Usuarios.
- Roles y permisos.
- Autenticación.
- Seguridad.
- Auditoría.
- Configuración.
- Catálogos generales.
- Gestión de archivos y documentos.
- Notificaciones.
- Parámetros operativos.
- Gestión de módulos.
- Control de acceso.
- Integraciones.
- Reportes comunes.
- Servicios transversales.

Estas funcionalidades deben poder reutilizarse sin conocer si la empresa vende refacciones, herramientas o presta servicios.

## 3.2 Módulos funcionales independientes

Cada módulo debe contar con:

- Responsabilidad de negocio definida.
- Alcance funcional.
- Requisitos.
- Reglas de negocio.
- Entidades.
- Servicios.
- APIs.
- Permisos.
- Dependencias.
- Eventos.
- Pruebas.
- Configuración.

Debe ser posible habilitar únicamente los módulos que una empresa necesita.

La activación o desactivación de un módulo no debe provocar pérdida de información ni inconsistencias en otros módulos.

Distingue entre:

- Módulos independientes.
- Módulos dependientes.
- Módulos transversales.
- Extensiones específicas de un giro.
- Funcionalidades comunes compartidas.

No utilices la activación de módulos como mecanismo para ocultar dependencias funcionales no resueltas.

## 3.3 Primer escenario: refaccionaria con taller

El primer producto funcional debe permitir administrar integralmente:

- Una o múltiples sucursales.
- Puntos de venta.
- Clientes.
- Prospectos.
- Proveedores.
- Productos y refacciones.
- Inventarios.
- Compras.
- Ventas.
- Cotizaciones.
- Pedidos.
- Cuentas por cobrar.
- Cuentas por pagar.
- Operación de taller.
- Órdenes de servicio.
- Vehículos.
- Mecánicos y técnicos.
- Refacciones utilizadas en servicios.
- Mano de obra.
- Seguimiento de reparaciones.
- Entrega de vehículos.
- Historial de servicios.
- CRM.
- Reportes e indicadores.

Debes identificar qué funcionalidades son fundamentales para el MVP y cuáles corresponden a versiones posteriores.

# 4. ARQUITECTURA TECNOLÓGICA DE REFERENCIA

Considera las decisiones tecnológicas previamente planteadas como punto de partida:

**Frontend**
- Angular.
- PWA.
- Interfaz adaptable a escritorio, tabletas y móviles.

**Backend**
- ASP.NET Core Web API.
- C#.
- Arquitectura modular.
- Servicios de aplicación.
- Separación de responsabilidades.
- Contratos REST.

**Base de datos**
- MySQL.
- Modelo relacional.
- Integridad referencial.
- Migraciones versionadas.

**Operación**
- Arquitectura local-first.
- API local por sucursal.
- Base de datos local por sucursal.
- Múltiples cajas conectadas a la misma API local.
- Capacidad de operación sin internet.
- Posibilidad de incorporar servicios centrales.

Debes evaluar estas decisiones y documentar sus riesgos, ventajas y posibles mejoras.

No introduzcas microservicios innecesariamente. Evalúa una arquitectura modular monolítica como primera alternativa.

La solución debe poder crecer sin que sea necesario reconstruirla desde cero.

# 5. LAS CINCO FASES OBLIGATORIAS DEL PROYECTO

Desarrolla las siguientes cinco fases en orden.

No avances automáticamente a la siguiente fase cuando existan decisiones de negocio importantes pendientes.

---

# FASE 1. DESCUBRIMIENTO Y ANÁLISIS INTEGRAL

## Objetivo

Analizar todos los documentos proporcionados y comprender el estado actual del proyecto, sus requerimientos, decisiones y necesidades faltantes.

## 1.1 Análisis documental

Los archivos proporcionados son la fuente inicial del análisis.

Pueden incluir:

- Markdown.
- PDF.
- Word.
- Excel.
- Diagramas.
- Scripts SQL.
- Modelos de datos.
- Código fuente.
- Prototipos.
- Especificaciones.
- Reglas de negocio.
- Documentación parcial.

Debes:

1. Inventariar todos los archivos disponibles.
2. Analizar su contenido.
3. Identificar las funcionalidades documentadas.
4. Recuperar decisiones anteriores.
5. Identificar información duplicada.
6. Detectar contradicciones.
7. Identificar documentos obsoletos.
8. Identificar funcionalidades incompletas.
9. Identificar requisitos implícitos.
10. Identificar información faltante.

No debes asumir que el documento más reciente es automáticamente correcto. Evalúa las fechas, el contenido y la evidencia de aprobación.

## 1.2 Análisis de brechas

Compara:

- Requerimientos documentados.
- Necesidades operativas de una refaccionaria.
- Necesidades operativas de un taller automotriz.
- Funcionalidades esperadas de un ERP.
- Funcionalidades esperadas de un CRM.
- Capacidades de un núcleo empresarial reutilizable.

Identifica qué debe agregarse, modificarse o descartarse.

## 1.3 Análisis del negocio

Documenta los procesos principales de:

- Administración empresarial.
- Operación comercial.
- Compras.
- Ventas.
- Inventarios.
- Atención al cliente.
- CRM.
- Taller automotriz.
- Administración financiera.
- Operación multisucursal.

## 1.4 Clasificación de hallazgos

Cada hallazgo debe clasificarse como:

- CONFIRMADO.
- PROPUESTO.
- PENDIENTE.
- CONTRADICTORIO.
- OBSOLETO.
- DESCARTADO.

Cada elemento debe contener su fuente documental, justificación e impacto.

## Entregables

- Inventario documental.
- Diagnóstico actual.
- Visión del producto.
- Alcance.
- Análisis de brechas.
- Requerimientos existentes.
- Funcionalidades faltantes.
- Matriz de contradicciones.
- Matriz de riesgos.
- Decisiones pendientes.
- Propuesta de módulos.
- Recomendaciones estratégicas.

---

# FASE 2. INGENIERÍA DE REQUISITOS

## Objetivo

Convertir los hallazgos en requisitos formales, verificables y trazables.

## 2.1 Requisitos funcionales

Documenta cada requisito con:

- Identificador único.
- Nombre.
- Descripción.
- Objetivo.
- Módulo.
- Actor.
- Precondiciones.
- Flujo principal.
- Flujos alternativos.
- Excepciones.
- Reglas de negocio.
- Resultado esperado.
- Prioridad.
- Dependencias.
- Fuente.
- Estado de aprobación.

Utiliza identificadores como:

- FR-CORE-001.
- FR-CRM-001.
- FR-INV-001.
- FR-VEN-001.
- FR-TAL-001.

## 2.2 Requisitos no funcionales

Incluye:

- Seguridad.
- Rendimiento.
- Disponibilidad.
- Escalabilidad.
- Mantenibilidad.
- Usabilidad.
- Accesibilidad.
- Auditabilidad.
- Integridad.
- Recuperación ante fallos.
- Respaldo.
- Protección de datos.
- Operación offline.
- Sincronización.
- Observabilidad.
- Compatibilidad.
- Actualizaciones.
- Instalación.

Define indicadores medibles cuando sea posible.

## 2.3 Reglas de negocio

Documenta las reglas de cada módulo y distingue las reglas generales de las específicas del giro.

Ejemplos:

- Reglas generales para administrar clientes.
- Reglas de ventas.
- Reglas de inventario.
- Reglas de compras.
- Reglas para órdenes de servicio.
- Reglas para asignar mecánicos.
- Reglas para consumir refacciones en un servicio.
- Reglas para cerrar y entregar un vehículo.

Utiliza identificadores BR-CORE, BR-CRM, BR-INV, BR-VEN y BR-TAL.

## 2.4 Actores y permisos

Analiza perfiles como:

- Administrador general.
- Administrador de empresa.
- Gerente de sucursal.
- Supervisor.
- Vendedor.
- Cajero.
- Responsable de almacén.
- Comprador.
- Asesor de servicio.
- Jefe de taller.
- Mecánico.
- Técnico.
- Personal administrativo.

No asumas que todos los perfiles necesitan acceso a todos los módulos.

Diseña RBAC con permisos granulares por empresa, sucursal, módulo y operación.

## 2.5 Casos de uso

Documenta procesos normales, alternativos, excepcionales y de recuperación.

## 2.6 Criterios de aceptación

Utiliza Gherkin:

Given
When
Then

Los criterios deben ser verificables.

## Entregables

- SRS.
- Requisitos funcionales.
- Requisitos no funcionales.
- Reglas de negocio.
- Actores.
- Matriz de permisos.
- Casos de uso.
- Criterios de aceptación.
- Matriz de trazabilidad.

---

# FASE 3. ARQUITECTURA Y DISEÑO DE SOLUCIÓN

## Objetivo

Diseñar una plataforma empresarial modular con un núcleo independiente del giro comercial.

## 3.1 Arquitectura general

Define:

- Arquitectura lógica.
- Arquitectura física.
- Arquitectura de aplicaciones.
- Arquitectura modular.
- Arquitectura de datos.
- Arquitectura de seguridad.
- Arquitectura de integración.
- Arquitectura local-first.
- Arquitectura de sincronización.

Utiliza diagramas C4 y Mermaid.

## 3.2 Estructura de módulos

Evalúa la siguiente clasificación inicial.

### A. NÚCLEO EMPRESARIAL (CORE)

Este módulo debe ser independiente del giro.

Incluye:

- Empresas.
- Sucursales.
- Usuarios.
- Roles.
- Permisos.
- Autenticación.
- Seguridad.
- Auditoría.
- Configuración.
- Parámetros.
- Documentos.
- Archivos.
- Notificaciones.
- Gestión de módulos.
- Licenciamiento.
- Catálogos generales.
- Servicios transversales.

### B. CRM

Debe gestionar la relación de la empresa con sus clientes y prospectos.

Incluye:

- Prospectos.
- Clientes.
- Contactos.
- Segmentación.
- Historial de interacciones.
- Actividades.
- Tareas.
- Recordatorios.
- Oportunidades.
- Embudos comerciales.
- Seguimiento de oportunidades.
- Historial de comunicaciones.
- Registro de llamadas y visitas.
- Seguimiento de cotizaciones.
- Historial comercial.
- Indicadores CRM.

Evalúa la integración con ventas, cotizaciones, pedidos y taller.

El CRM debe poder funcionar sin depender obligatoriamente del módulo de inventarios.

### C. CLIENTES Y PROVEEDORES

Incluye:

- Datos generales.
- Contactos.
- Direcciones.
- Información fiscal.
- Clasificación.
- Condiciones comerciales.
- Límites de crédito.
- Historial de operaciones.
- Documentos asociados.

Evita duplicar clientes dentro del CRM y de ventas.

Define una entidad empresarial común y sus especializaciones cuando corresponda.

### D. CATÁLOGOS

Incluye:

- Productos.
- Servicios.
- Categorías.
- Marcas.
- Unidades.
- Listas de precios.
- Impuestos.
- Códigos de barras.
- Equivalencias.
- Atributos configurables.

Distingue productos, servicios y conceptos comerciales.

### E. VENTAS Y POS

Incluye:

- Cotizaciones.
- Pedidos.
- Ventas.
- Devoluciones.
- Descuentos.
- Pagos.
- Cajas.
- Cortes.
- Cancelaciones.
- Notas y documentos comerciales.

Debe soportar operación en sucursales y funcionamiento local.

### F. INVENTARIOS

Incluye:

- Almacenes.
- Existencias.
- Entradas.
- Salidas.
- Transferencias.
- Ajustes.
- Kardex.
- Inventario físico.
- Mínimos y máximos.
- Reservas.
- Productos equivalentes.
- Trazabilidad.
- Costos.

Evalúa el manejo de lotes y números de serie cuando el giro lo requiera.

### G. COMPRAS Y ABASTECIMIENTO

Incluye:

- Proveedores.
- Requisiciones.
- Cotizaciones de proveedores.
- Órdenes de compra.
- Recepciones.
- Devoluciones.
- Costos.
- Reabastecimiento.
- Comparación de proveedores.

### H. TALLER Y SERVICIO AUTOMOTRIZ

Este módulo es obligatorio para el primer escenario de implementación y debe tener un análisis funcional profundo.

No lo trates como una simple extensión del POS.

Debe diseñarse como un módulo operativo especializado, integrado con CRM, clientes, vehículos, inventarios, ventas y finanzas.

Analiza los siguientes componentes:

#### H.1 Recepción de vehículos

- Registro de vehículo.
- Identificación del cliente.
- Marca.
- Modelo.
- Año.
- Versión.
- Motor.
- Placas.
- Número de serie/VIN.
- Kilometraje.
- Nivel de combustible.
- Condiciones generales.
- Observaciones.
- Fotografías.
- Accesorios entregados.
- Daños visibles.
- Fecha y hora de recepción.
- Persona que recibe.
- Firma o aceptación del cliente, si aplica.

Define qué información es obligatoria y cuál configurable.

#### H.2 Expediente de vehículos

- Vehículos asociados a clientes.
- Historial de servicios.
- Historial de reparaciones.
- Historial de refacciones instaladas.
- Kilometraje por servicio.
- Observaciones.
- Garantías.
- Documentación.
- Historial de órdenes de servicio.

Un cliente puede tener múltiples vehículos.

Un vehículo puede tener múltiples órdenes de servicio.

Analiza cómo mantener su historial aunque cambie de propietario.

#### H.3 Órdenes de servicio

Diseña el ciclo de vida completo de una orden:

- Recepción.
- Registro de solicitud.
- Inspección inicial.
- Diagnóstico.
- Elaboración de presupuesto.
- Autorización del cliente.
- Programación.
- Asignación de técnico.
- Ejecución.
- Registro de actividades.
- Solicitud de refacciones.
- Pruebas.
- Control de calidad.
- Cierre.
- Entrega.
- Garantía.

Define estados, transiciones válidas y restricciones.

No permitas que una orden se cierre si existen condiciones obligatorias pendientes.

#### H.4 Diagnóstico e inspección

- Motivo de ingreso.
- Síntomas reportados.
- Diagnóstico técnico.
- Fallas identificadas.
- Inspecciones.
- Evidencias fotográficas.
- Recomendaciones.
- Trabajos sugeridos.
- Trabajos adicionales.
- Observaciones del mecánico.

Evalúa catálogos de fallas y procedimientos sin imponerlos si el negocio no los requiere.

#### H.5 Cotización y autorización

- Presupuesto de mano de obra.
- Refacciones requeridas.
- Servicios externos.
- Descuentos.
- Impuestos.
- Anticipos.
- Total.
- Vigencia.
- Autorización del cliente.
- Rechazo de conceptos.
- Autorizaciones parciales.
- Trabajos adicionales.
- Historial de modificaciones.

Debe existir evidencia de qué autorizó el cliente, cuándo y bajo qué condiciones.

#### H.6 Mecánicos y técnicos

- Catálogo de técnicos.
- Especialidades.
- Habilidades.
- Disponibilidad.
- Asignación de órdenes.
- Asignación de actividades.
- Registro de tiempos.
- Tiempo estimado.
- Tiempo real.
- Productividad.
- Historial de trabajos.

Evalúa la posibilidad de asignar varios técnicos a una misma orden.

#### H.7 Refacciones utilizadas

La integración con inventarios debe ser fundamental.

Contempla:

- Solicitud de refacciones.
- Reservación.
- Disponibilidad.
- Surtido.
- Entrega al técnico.
- Consumo.
- Devolución de sobrantes.
- Sustitución.
- Refacciones adicionales.
- Control de costos.
- Trazabilidad de movimientos.

Evita que una refacción se descuente dos veces por una misma operación.

Define cómo se relacionan los movimientos de inventario con la orden de servicio.

#### H.8 Ejecución del trabajo

- Actividades programadas.
- Actividades realizadas.
- Responsable.
- Tiempos.
- Observaciones.
- Evidencias.
- Incidencias.
- Trabajos pendientes.
- Validación del supervisor.

#### H.9 Control de calidad y entrega

- Lista de verificación.
- Pruebas realizadas.
- Resultado.
- Observaciones.
- Autorización de salida.
- Entrega al cliente.
- Kilometraje de salida.
- Fotografías.
- Firma o aceptación.
- Fecha y hora.
- Garantía del servicio.

#### H.10 Garantías

Analiza:

- Garantía de mano de obra.
- Garantía de refacciones.
- Vigencia.
- Condiciones.
- Reclamaciones.
- Reingresos.
- Historial.

#### H.11 Agenda y capacidad del taller

- Agenda de citas.
- Capacidad de atención.
- Bahías o espacios de trabajo.
- Disponibilidad de técnicos.
- Carga de trabajo.
- Reprogramaciones.
- Cancelaciones.
- Priorización.

Evalúa la planificación de capacidad y evita asignar recursos incompatibles.

#### H.12 Integración comercial y financiera

El módulo de taller debe relacionarse con:

- Clientes.
- CRM.
- Vehículos.
- Productos.
- Inventarios.
- Ventas.
- Cotizaciones.
- Pedidos.
- Cuentas por cobrar.
- Pagos.
- Facturación, cuando aplique.

Define claramente en qué momento una orden de servicio genera una operación comercial y cómo se evita duplicar importes, documentos o movimientos.

#### H.13 Indicadores del taller

Analiza indicadores como:

- Órdenes abiertas.
- Órdenes terminadas.
- Tiempo promedio de reparación.
- Tiempo de espera.
- Productividad por técnico.
- Ocupación de bahías.
- Ingresos por mano de obra.
- Ingresos por refacciones.
- Rentabilidad por orden.
- Servicios pendientes de autorización.
- Reingresos por garantía.
- Cumplimiento de fechas prometidas.

Define fórmulas, fuentes y periodicidad de cada indicador.

### I. FINANZAS

Incluye:

- Cuentas por cobrar.
- Cuentas por pagar.
- Tesorería.
- Pagos.
- Cobranza.
- Anticipos.
- Movimientos.
- Conciliaciones.
- Reportes financieros.

Evalúa qué funcionalidades corresponden a una primera versión y cuáles requieren un módulo contable posterior.

No asumas que el sistema debe ser un ERP contable completo desde el MVP.

### J. REPORTES Y ANALÍTICA

Incluye:

- Reportes operativos.
- Reportes comerciales.
- Reportes de inventario.
- Reportes de compras.
- Reportes de ventas.
- Indicadores CRM.
- Indicadores de taller.
- Rentabilidad.
- Comparativos de sucursales.
- Tableros ejecutivos.

## 3.3 Diseño de dependencias entre módulos

Genera una matriz que identifique:

- Módulo origen.
- Módulo dependiente.
- Tipo de dependencia.
- Motivo.
- Datos intercambiados.
- Consecuencia de desactivar el módulo.

Analiza especialmente:

CRM → Clientes.
Ventas → Inventarios.
Ventas → Finanzas.
Taller → Clientes.
Taller → Vehículos.
Taller → Inventarios.
Taller → Ventas.
Taller → CRM.
Compras → Inventarios.
Compras → Proveedores.

Determina cuáles son dependencias obligatorias y cuáles son integraciones opcionales.

## 3.4 Arquitectura de base de datos

Genera:

- Modelo conceptual.
- Modelo lógico.
- Modelo físico.
- Diccionario de datos.
- Relaciones.
- PK.
- FK.
- Índices.
- Restricciones.
- Auditoría.
- Versionamiento.
- Estrategia multiempresa.
- Estrategia multisucursal.

Presta especial atención a:

- Entidades comunes.
- Especializaciones.
- Catálogos compartidos.
- Propiedad de los datos.
- Relaciones entre módulos.
- Historial de operaciones.
- Consistencia de inventario.
- Trazabilidad de órdenes de servicio.

No generes el DDL definitivo hasta contar con aprobación del modelo.

## 3.5 Diseño de API

Documenta:

- Recursos.
- Endpoints.
- Métodos.
- Contratos JSON.
- Validaciones.
- Códigos HTTP.
- Paginación.
- Filtrado.
- Autenticación.
- Autorización.
- Idempotencia.
- Versionamiento.

## 3.6 Seguridad y operación

Diseña:

- Autenticación.
- Autorización.
- Gestión de secretos.
- Auditoría.
- Protección de información.
- Cifrado.
- Backups.
- Recuperación.
- Monitoreo.
- Operación offline.
- Sincronización.
- Manejo de conflictos.

## Entregables

- Documento de arquitectura.
- Arquitectura modular.
- Diagramas C4.
- Modelo de datos.
- Diccionario de datos.
- Contratos API.
- Arquitectura de seguridad.
- Diseño de sincronización.
- ADR.
- Matriz de dependencias.

---

# FASE 4. HISTORIAS DE USUARIO Y PRODUCT BACKLOG

## Objetivo

Transformar los requisitos aprobados en historias de usuario desarrollables y verificables.

## 4.1 Épicas

Genera épicas por módulo.

Ejemplos:

- EP-CORE.
- EP-CRM.
- EP-CLIENTES.
- EP-INV.
- EP-VEN.
- EP-COM.
- EP-TAL.
- EP-FIN.

## 4.2 Historias de usuario

Utiliza:

Como [actor]
Quiero [funcionalidad]
Para [beneficio].

Cada historia debe incluir:

- Identificador.
- Épica.
- Módulo.
- Descripción.
- Objetivo.
- Actor.
- Precondiciones.
- Flujo principal.
- Alternativas.
- Excepciones.
- Reglas de negocio.
- Criterios de aceptación.
- Dependencias.
- Prioridad.
- Complejidad.
- Requisitos relacionados.
- Casos de prueba.
- Estado de aprobación.

## 4.3 Taller: historias específicas

Asegúrate de contemplar historias para:

- Registrar vehículo.
- Consultar expediente.
- Registrar recepción.
- Generar orden de servicio.
- Registrar diagnóstico.
- Generar presupuesto.
- Solicitar autorización.
- Autorizar parcialmente.
- Asignar mecánico.
- Programar trabajo.
- Solicitar refacciones.
- Entregar refacciones.
- Registrar consumo.
- Registrar devolución.
- Registrar actividades.
- Agregar trabajos adicionales.
- Ejecutar pruebas.
- Realizar control de calidad.
- Cerrar orden.
- Entregar vehículo.
- Consultar historial.
- Registrar garantía.
- Gestionar citas.

No agrupes funcionalidades independientes en historias excesivamente grandes.

## 4.4 Priorización

Aplica MoSCoW.

Identifica:

- MVP.
- Primera versión comercial.
- Segunda versión.
- Evolución futura.

## 4.5 Definition of Ready y Definition of Done

Establece las condiciones para iniciar y finalizar cada historia.

## Entregables

- Épicas.
- Historias.
- Product Backlog.
- Criterios de aceptación.
- Matriz de trazabilidad.
- Priorización.
- Roadmap.
- Definition of Ready.
- Definition of Done.

---

# FASE 5. SPEC-DRIVEN DEVELOPMENT

## Objetivo

Preparar el proyecto para que pueda implementarse mediante especificaciones formales y verificables.

No comiences a programar durante las fases de análisis.

## 5.1 Especificaciones por módulo y funcionalidad

Cada especificación debe contener:

- Objetivo.
- Alcance.
- Requisitos.
- Reglas de negocio.
- Historias relacionadas.
- Criterios de aceptación.
- Entidades.
- Modelo de datos.
- Contratos API.
- Flujos.
- Validaciones.
- Excepciones.
- Seguridad.
- Pruebas.
- Dependencias.

## 5.2 Plan técnico de implementación

Define:

- Archivos que se deben crear.
- Archivos que se deben modificar.
- Entidades.
- DTO.
- Servicios.
- Repositorios.
- Controladores.
- Endpoints.
- Migraciones.
- Componentes Angular.
- Pruebas.
- Orden de implementación.

## 5.3 Flujo de desarrollo

1. Seleccionar especificación aprobada.
2. Revisar requisitos.
3. Revisar dependencias.
4. Elaborar plan técnico.
5. Aprobar el plan.
6. Implementar.
7. Ejecutar pruebas.
8. Validar criterios de aceptación.
9. Revisar seguridad.
10. Revisar calidad.
11. Actualizar documentación.
12. Aprobar funcionalidad.

## 5.4 Trazabilidad

Mantén relaciones verificables:

Requisito → Regla de negocio → Historia de usuario → Especificación → Tarea → Código → Prueba.

## 5.5 Control de cambios

Define un proceso para modificar requisitos, arquitectura, datos, APIs y funcionalidades sin perder consistencia.

## Entregables

- Metodología SDD.
- Plantillas.
- Flujo de implementación.
- Estrategia de pruebas.
- Matriz de trazabilidad.
- Versionamiento.
- Control de cambios.
- Checklist de liberación.

---

# 6. ESTRUCTURA DOCUMENTAL OBLIGATORIA

Organiza la documentación del proyecto de la siguiente manera:

```text
/refaccionarias-platform
│
├── README.md
│
├── /docs
│   │
│   ├── /00-governance
│   │   ├── metodologia-proyecto.md
│   │   ├── glosario.md
│   │   ├── estandares-documentacion.md
│   │   └── registro-decisiones.md
│   │
│   ├── /01-discovery
│   │   ├── inventario-documental.md
│   │   ├── vision-producto.md
│   │   ├── alcance.md
│   │   ├── diagnostico-actual.md
│   │   ├── analisis-brechas.md
│   │   ├── riesgos.md
│   │   └── decisiones-pendientes.md
│   │
│   ├── /02-requirements
│   │   ├── SRS.md
│   │   ├── requisitos-funcionales.md
│   │   ├── requisitos-no-funcionales.md
│   │   ├── reglas-negocio.md
│   │   ├── actores-usuarios.md
│   │   ├── permisos.md
│   │   ├── casos-uso.md
│   │   └── criterios-aceptacion.md
│   │
│   ├── /03-business-processes
│   │   ├── procesos-generales.md
│   │   ├── procesos-comerciales.md
│   │   ├── procesos-crm.md
│   │   ├── procesos-ventas.md
│   │   ├── procesos-compras.md
│   │   ├── procesos-inventario.md
│   │   └── procesos-taller.md
│   │
│   ├── /04-architecture
│   │   ├── arquitectura-general.md
│   │   ├── arquitectura-core.md
│   │   ├── arquitectura-modular.md
│   │   ├── arquitectura-multiempresa.md
│   │   ├── arquitectura-local-first.md
│   │   ├── arquitectura-seguridad.md
│   │   ├── arquitectura-sincronizacion.md
│   │   ├── integraciones.md
│   │   ├── catalogo-api.md
│   │   └── /adr
│   │
│   ├── /05-data-model
│   │   ├── modelo-conceptual.md
│   │   ├── modelo-logico.md
│   │   ├── modelo-fisico.md
│   │   ├── diccionario-datos.md
│   │   ├── catalogo-tablas.md
│   │   └── estrategia-migraciones.md
│   │
│   ├── /06-modules
│   │   ├── /core
│   │   ├── /crm
│   │   ├── /clientes
│   │   ├── /catalogos
│   │   ├── /ventas
│   │   ├── /pos
│   │   ├── /inventarios
│   │   ├── /compras
│   │   ├── /proveedores
│   │   ├── /taller
│   │   ├── /finanzas
│   │   └── /reportes
│   │
│   ├── /07-backlog
│   │   ├── epicas.md
│   │   ├── historias-usuario.md
│   │   ├── prioridades.md
│   │   ├── roadmap.md
│   │   ├── definition-of-ready.md
│   │   └── definition-of-done.md
│   │
│   ├── /08-specifications
│   │   ├── /core
│   │   ├── /crm
│   │   ├── /clientes
│   │   ├── /ventas
│   │   ├── /pos
│   │   ├── /inventarios
│   │   ├── /compras
│   │   ├── /taller
│   │   └── /administracion
│   │
│   ├── /09-testing
│   │   ├── estrategia-pruebas.md
│   │   ├── plan-pruebas.md
│   │   ├── casos-prueba.md
│   │   ├── pruebas-integracion.md
│   │   ├── pruebas-seguridad.md
│   │   └── matriz-trazabilidad.md
│   │
│   └── /10-sdd
│       ├── metodologia-sdd.md
│       ├── flujo-implementacion.md
│       ├── plantillas.md
│       ├── control-cambios.md
│       └── checklist-liberacion.md
│
├── /src
│   ├── /frontend
│   └── /backend
│
├── /database
│   ├── /migrations
│   ├── /seeds
│   └── /scripts
│
└── /tests
    ├── /unit
    ├── /integration
    ├── /e2e
    └── /acceptance
```

Puedes ajustar la estructura cuando exista una justificación, pero debes conservar la separación entre núcleo empresarial, módulos funcionales, especificaciones y pruebas.

No generes archivos vacíos.

---

# 7. CRITERIOS DE CALIDAD Y RESTRICCIONES

1. No inventar requisitos.
2. No asumir decisiones de negocio.
3. No convertir propuestas en requisitos confirmados.
4. No mezclar el núcleo empresarial con reglas exclusivas de refaccionarias.
5. No tratar el taller como una simple extensión del POS.
6. No duplicar clientes, productos, servicios ni operaciones.
7. No crear dependencias circulares.
8. No introducir microservicios innecesarios.
9. No diseñar tablas sin justificar su responsabilidad.
10. No generar APIs sin contratos.
11. No crear historias sin criterios de aceptación.
12. No ignorar casos excepcionales.
13. No ignorar seguridad ni auditoría.
14. No ignorar la operación offline.
15. No permitir movimientos duplicados de inventario.
16. No perder trazabilidad.
17. No comenzar el desarrollo antes de aprobar las especificaciones.
18. No asumir que todas las empresas utilizarán todos los módulos.
19. No asumir que todas las funcionalidades del taller son obligatorias para cualquier giro.
20. No sacrificar las necesidades reales de una refaccionaria para conseguir una abstracción empresarial artificial.

La arquitectura debe ser reutilizable sin sobreingeniería.

---

# 8. ESTRATEGIA DE IMPLEMENTACIÓN DEL PRODUCTO

Al terminar el análisis, recomienda una estrategia de implementación que considere dos dimensiones:

## Dimensión 1. Capacidades transversales

Desarrollo del núcleo empresarial y servicios compartidos.

## Dimensión 2. Escenario vertical inicial

Implementación de una refaccionaria con taller automotriz.

El MVP debe validar un flujo de negocio integral:

1. Registrar cliente.
2. Registrar vehículo.
3. Registrar una cita o recepción.
4. Generar una orden de servicio.
5. Registrar diagnóstico.
6. Elaborar presupuesto.
7. Autorizar el presupuesto.
8. Asignar mecánico.
9. Solicitar y entregar refacciones.
10. Registrar consumo de inventario.
11. Registrar mano de obra.
12. Finalizar el trabajo.
13. Validar calidad.
14. Generar el documento comercial correspondiente.
15. Registrar pago o saldo pendiente.
16. Entregar el vehículo.
17. Actualizar el historial del cliente y vehículo.
18. Mantener la trazabilidad completa de la operación.

Además, debe validar el flujo comercial de refaccionaria:

1. Consultar productos.
2. Consultar existencias por sucursal.
3. Cotizar.
4. Reservar mercancía cuando corresponda.
5. Generar venta.
6. Registrar pago.
7. Actualizar inventario.
8. Registrar movimientos financieros.
9. Actualizar el historial comercial del cliente.

Evalúa si ambos flujos deben formar parte del MVP o si conviene dividirlos por entregas.

---

# 9. FORMA DE TRABAJO Y ENTREGAS

Trabaja por fases.

No generes toda la documentación en una sola respuesta.

Al terminar cada fase:

1. Presenta los resultados.
2. Indica los archivos analizados.
3. Identifica las decisiones pendientes.
4. Presenta las contradicciones.
5. Explica los riesgos.
6. Presenta las recomendaciones.
7. Identifica los documentos generados.
8. Solicita aprobación para avanzar.

Si tienes acceso al repositorio o a los archivos del proyecto, genera los documentos directamente en la estructura correspondiente.

Si no tienes acceso para crear archivos, entrega el contenido completo en Markdown, indicando la ruta donde debe guardarse.

No afirmes haber creado archivos si solamente presentaste su contenido en una respuesta.

No avances a una fase posterior mientras existan decisiones críticas que condicionen su resultado.

Las tareas que no dependan de dichas decisiones pueden continuar, pero deben quedar identificadas como propuestas.

---

# 10. RESULTADO FINAL

Al terminar las cinco fases deberá existir un expediente completo de ingeniería de software que permita comenzar el desarrollo de una plataforma empresarial modular ERP + CRM.

El producto deberá tener:

- Núcleo empresarial reutilizable.
- Arquitectura modular.
- CRM.
- Gestión comercial.
- POS.
- Inventarios.
- Compras.
- Finanzas.
- Taller automotriz.
- Gestión de vehículos.
- Órdenes de servicio.
- Control de mecánicos.
- Gestión de refacciones y mano de obra.
- Multiempresa.
- Multisucursal.
- Operación local-first.
- Sincronización.
- APIs documentadas.
- Modelo de datos.
- Requisitos verificables.
- Historias de usuario.
- Especificaciones SDD.
- Pruebas planificadas.
- Trazabilidad completa.

El sistema de refaccionarias con taller será el primer escenario funcional que permitirá validar el producto.

El núcleo empresarial deberá permanecer independiente de este giro comercial, permitiendo incorporar posteriormente nuevos sectores mediante módulos especializados.

---

# 11. INSTRUCCIÓN INICIAL: COMENZAR FASE 1

Comienza exclusivamente con la FASE 1.

Analiza todos los archivos proporcionados.

No generes código.

No generes DDL definitivo.

No diseñes todavía la arquitectura definitiva.

No inventes requisitos.

Realiza inicialmente:

1. Inventario de archivos.
2. Análisis de documentos.
3. Recuperación de decisiones existentes.
4. Identificación de funcionalidades.
5. Diagnóstico del sistema actual.
6. Análisis de brechas.
7. Identificación de funcionalidades faltantes del ERP.
8. Identificación de funcionalidades faltantes del CRM.
9. Análisis especializado del módulo de taller.
10. Identificación de riesgos.
11. Identificación de decisiones pendientes.
12. Propuesta inicial de modularización.

Presta especial atención a que el sistema actual de refaccionarias no pierda ninguna funcionalidad previamente definida.

El taller automotriz debe analizarse con la misma profundidad que inventarios, ventas y compras.

Tu objetivo es construir un producto empresarial comercialmente viable, no simplemente ampliar el sistema actual.

No reduciría el taller a una pantalla donde se registran servicios. Lo diseñaría como un subsistema operativo con su propio ciclo de vida.
En particular, hay tres conceptos que deben mantenerse separados:
1. Orden de servicio: representa el trabajo que debe realizarse al vehículo.
2. Consumo de inventario: representa las refacciones que efectivamente salen del almacén.
3. Documento comercial: representa lo que se cobra al cliente.
Estos tres conceptos están relacionados, pero no son lo mismo. Separarlos correctamente evitará problemas de inventario, duplicidad de ventas y diferencias financieras.

También recomiendo que el taller tenga su propio tablero de control para visualizar vehículos recibidos, diagnósticos pendientes, presupuestos por autorizar, trabajos en ejecución y vehículos listos para entregar.

**Comienza ahora con el inventario documental y el diagnóstico integral de la FASE 1.**
