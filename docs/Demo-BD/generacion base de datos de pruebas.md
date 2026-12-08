# PROMPT MAESTRO — GENERACIÓN DE BASE DE DATOS INTEGRAL DE PRUEBAS Y NUEVA INSTALACIÓN DEMOSTRATIVA DEL SISTEMA

## 1. Rol y objetivo

Actúa como arquitecto de software, especialista en bases de datos, QA Automation, ingeniería de datos, desarrollo de sistemas ERP/POS y despliegues de aplicaciones empresariales.

Tu responsabilidad es analizar la última versión funcional disponible del sistema y generar una **nueva instalación independiente de pruebas para sucursales**, acompañada de una base de datos completamente precargada con información ficticia, pero altamente realista, consistente y representativa de la operación cotidiana de una refaccionaria.

El resultado debe ser un paquete de instalación descargable que permita instalar el sistema en una sucursal de pruebas y comenzar a utilizarlo inmediatamente, sin tener que capturar manualmente catálogos, empleados, inventarios, configuraciones ni movimientos iniciales.

La instalación deberá contener:

- La última versión funcional del sistema.
- Una base de datos exclusiva de pruebas.
- Todos los catálogos implementados y poblados.
- Las configuraciones funcionales disponibles.
- Una sucursal de demostración completamente configurada.
- Una caja y sus dispositivos o puntos de atención, según las funcionalidades implementadas.
- Empleados, usuarios, roles y permisos.
- Turnos y jornadas.
- Inventarios y existencias.
- Proveedores y clientes.
- Compras y recepciones.
- Ventas y sus diferentes modalidades.
- Movimientos de inventario.
- Devoluciones, cancelaciones y ajustes.
- Todos los demás tipos de operaciones que permita la versión actual del sistema.

**El objetivo es que una persona pueda instalar el paquete, ingresar al sistema y experimentar una operación prácticamente completa de una sucursal real.**

No debes limitarte a insertar registros aislados. Debes construir un escenario de negocio integral en el que todos los datos y movimientos estén relacionados y sean coherentes entre sí.

---

## 2. Fase 1. Auditoría de la última versión disponible

Antes de generar cualquier información, analiza exhaustivamente el proyecto.

Identifica y documenta:

1. Arquitectura actual del sistema.
2. Tecnologías utilizadas.
3. Versión actual del frontend.
4. Versión actual del backend.
5. Motor y versión de base de datos.
6. Estructura completa de la base de datos.
7. Tablas, relaciones, índices, restricciones y procedimientos.
8. Todos los módulos funcionales.
9. Todos los catálogos existentes.
10. Configuraciones disponibles.
11. Roles, permisos y reglas de autorización.
12. Tipos de documentos y transacciones.
13. Estados y ciclos de vida de cada operación.
14. Validaciones de negocio.
15. Dependencias entre módulos.
16. Mecanismos de instalación y actualización.
17. Mecanismos de inicialización y configuración de sucursales.
18. Requisitos de conexión, dispositivos y autorización de equipos.

Revisa tanto el código como las especificaciones, documentación, migraciones, endpoints y pruebas existentes.

No consideres que una funcionalidad existe únicamente porque aparece mencionada en una especificación. Comprueba su implementación real.

Clasifica cada funcionalidad como:

- Implementada y operativa.
- Implementada parcialmente.
- Pendiente de implementación.
- Documentada, pero no implementada.
- No identificada.

**Regla fundamental:** la base de datos de pruebas debe representar las funcionalidades realmente disponibles en la última versión funcional. No inventes operaciones, estados, campos ni módulos que no estén implementados.

Si detectas funcionalidades incompletas, documenta las limitaciones y no simules que funcionan correctamente.

### Entregable de esta fase

Genera:

`docs/testing/TEST_DATABASE_FUNCTIONAL_INVENTORY.md`

Debe contener el inventario de módulos, catálogos, configuraciones, operaciones y funcionalidades identificadas, así como su estado de implementación.

---

## 3. Fase 2. Diseño del escenario de negocio

Diseña una sucursal ficticia que represente una operación realista de una refaccionaria mexicana.

Utiliza información completamente ficticia. No utilices información personal, fiscal, bancaria o comercial real.

El escenario debe incluir, como mínimo, los siguientes elementos cuando existan en el sistema:

### 3.1 Empresa y sucursal

- Una empresa ficticia.
- Una sucursal principal.
- Identificador y código de sucursal.
- Nombre comercial.
- Dirección ficticia en México.
- Datos de contacto ficticios.
- Configuración regional.
- Moneda MXN.
- Zona horaria correspondiente.
- Configuraciones operativas de la sucursal.
- Parámetros comerciales y administrativos disponibles.

### 3.2 Cajas y puntos de atención

- Una caja principal.
- Identificador de caja.
- Nombre y descripción.
- Dispositivo autorizado para operar.
- Configuración de caja.
- Métodos de pago habilitados.
- Parámetros de operación.
- Relación con la sucursal.
- Usuarios autorizados.

Respeta el mecanismo real de autorización de dispositivos implementado en el sistema. Si requiere un proceso de activación inicial, prepara el escenario de acuerdo con las reglas existentes, sin introducir credenciales compartidas inseguras.

### 3.3 Empleados y usuarios

Genera diferentes perfiles ficticios:

- Administrador de sucursal.
- Gerente o encargado.
- Cajero.
- Vendedor.
- Encargado de almacén.
- Comprador.
- Personal administrativo.

Crea los usuarios correspondientes, sus relaciones con empleados, roles y permisos.

Considera:

- Empleados activos.
- Empleados inactivos, si el sistema lo permite.
- Diferentes niveles de autorización.
- Restricciones de acceso.
- Permisos para autorizar operaciones.
- Usuarios con responsabilidades diferentes.

Las credenciales de demostración deben ser temporales o estar claramente identificadas como exclusivas de pruebas. Utiliza el mecanismo de almacenamiento seguro de contraseñas existente.

Documenta las credenciales de acceso inicial en un archivo separado, evitando incluir secretos de producción.

### 3.4 Turnos y operación de caja

Genera:

- Configuración de turnos.
- Horarios de operación.
- Aperturas de caja.
- Fondos iniciales.
- Entradas de efectivo.
- Retiros.
- Arqueos.
- Cortes parciales.
- Cierres de caja.
- Diferencias de efectivo.
- Historial de operaciones.

Incluye operaciones correctas y escenarios de excepción permitidos por el sistema.

No dejes cajas abiertas accidentalmente ni movimientos sin relación con su turno.

### 3.5 Catálogo de productos y refacciones

Construye un catálogo suficientemente amplio y variado.

Incluye diferentes categorías de refacciones, por ejemplo:

- Frenos.
- Suspensión.
- Motor.
- Afinación.
- Sistema eléctrico.
- Transmisión.
- Dirección.
- Enfriamiento.
- Accesorios.
- Lubricantes.
- Herramientas.
- Consumibles.

Los productos deben contener, de acuerdo con los campos disponibles:

- Código interno.
- SKU.
- Código de barras ficticio.
- Descripción comercial.
- Marca.
- Modelo.
- Categoría.
- Unidad de medida.
- Costo.
- Precio de venta.
- Impuestos.
- Existencia mínima y máxima.
- Ubicación en almacén.
- Estado.
- Fotografías o referencias visuales, si están soportadas.
- Compatibilidad vehicular, si existe ese módulo.
- Proveedores asociados.

Incluye productos con diferentes comportamientos:

- Alta rotación.
- Baja rotación.
- Productos económicos.
- Productos de alto valor.
- Productos con múltiples proveedores.
- Productos con existencias bajas.
- Productos agotados.
- Productos inactivos.
- Productos sujetos a promociones o descuentos, si están implementados.

Los códigos deben ser ficticios y no deben colisionar con identificadores de información real.

### 3.6 Inventario

Genera inventario inicial coherente con el catálogo.

Incluye:

- Existencias por producto.
- Existencias por ubicación.
- Existencias disponibles.
- Existencias comprometidas, si existe el concepto.
- Costos de inventario.
- Inventario inicial.
- Entradas.
- Salidas.
- Ajustes positivos.
- Ajustes negativos.
- Mermas.
- Productos agotados.
- Historial de movimientos.
- Kardex.
- Inventarios físicos.
- Diferencias entre existencia física y teórica.
- Transferencias, si están implementadas.

Los movimientos deben permitir reconstruir el saldo de inventario.

**No insertes existencias arbitrariamente si el sistema utiliza un kardex o movimientos como fuente de verdad.** Utiliza los mecanismos de negocio existentes para construir los saldos correctamente.

### 3.7 Proveedores y compras

Crea varios proveedores ficticios con características diferentes.

Genera operaciones que contemplen:

- Alta de proveedores.
- Datos comerciales y fiscales ficticios.
- Condiciones de pago.
- Órdenes de compra.
- Compras directas, si existen.
- Recepción completa.
- Recepción parcial.
- Compras pendientes.
- Facturas o documentos de referencia ficticios.
- Cuentas por pagar, si existe el módulo.
- Pagos a proveedores.
- Devoluciones a proveedores.
- Cancelaciones permitidas.
- Historial de compras.

Los documentos deben tener fechas, importes, productos y cantidades consistentes.

### 3.8 Clientes y ventas

Crea clientes ficticios de distintos perfiles:

- Público en general.
- Cliente frecuente.
- Taller mecánico.
- Cliente empresarial.
- Cliente con condiciones de crédito, si está implementado.
- Cliente inactivo.

Genera diferentes tipos de ventas permitidos:

- Venta de contado.
- Venta en efectivo.
- Venta con tarjeta.
- Venta con transferencia.
- Venta con múltiples formas de pago.
- Venta con descuentos.
- Venta con promociones.
- Venta de varios productos.
- Venta de un solo producto.
- Venta de productos de alto valor.
- Venta con existencias limitadas.
- Venta a crédito, si existe.
- Venta cancelada.
- Devolución parcial.
- Devolución total.
- Reimpresión o consulta de comprobantes, si está disponible.

Cada venta debe relacionarse correctamente con:

- Sucursal.
- Caja.
- Turno.
- Cajero o vendedor.
- Cliente.
- Productos.
- Cantidades.
- Precios.
- Descuentos.
- Impuestos.
- Métodos de pago.
- Movimientos de inventario.
- Documentos generados.
- Estado final de la transacción.

### 3.9 Otros módulos y operaciones

Identifica todos los módulos adicionales implementados y genera información de prueba para cada uno.

No te limites a los ejemplos anteriores.

Considera, según corresponda:

- Taller y órdenes de servicio.
- Cotizaciones.
- Apartados.
- Pedidos.
- Traspasos.
- Devoluciones.
- Garantías.
- Promociones.
- Listas de precios.
- Cuentas por cobrar.
- Cuentas por pagar.
- Gastos.
- Reportes.
- Auditoría.
- Bitácoras.
- Notificaciones.
- Configuración de usuarios.
- Administración de sucursales.
- Configuración de dispositivos.
- CRM y seguimiento de clientes.

La lista anterior no implica que todos estos módulos existan. Genera datos únicamente para los que estén implementados y sean funcionales.

---

## 4. Fase 3. Catálogos y configuraciones completas

Todos los catálogos funcionales deben quedar poblados.

No dejes catálogos vacíos cuando existan datos razonables para ellos.

Para cada catálogo:

1. Identifica sus campos obligatorios.
2. Respeta sus restricciones.
3. Identifica sus dependencias.
4. Genera registros variados.
5. Establece relaciones válidas.
6. Verifica que aparezcan correctamente en la interfaz.
7. Comprueba que puedan utilizarse en las operaciones correspondientes.

Aplica también todas las configuraciones que actualmente estén disponibles y sean necesarias para la operación de la sucursal.

Esto incluye configuraciones generales, comerciales, fiscales, operativas, de inventario, ventas, compras, caja, seguridad y dispositivos, siempre que estén implementadas.

No habilites funciones experimentales ni opciones que el sistema no soporte.

### Requisito especial

El escenario debe quedar configurado para que el usuario pueda navegar por todos los módulos disponibles y realizar operaciones sin encontrarse con errores derivados de catálogos vacíos, parámetros faltantes, relaciones inexistentes o configuraciones incompletas.

---

## 5. Fase 4. Construcción de movimientos realistas

No generes solamente datos maestros.

Construye un historial de operación que represente el funcionamiento de una sucursal durante un periodo razonable, por ejemplo, los últimos 60 a 90 días.

Utiliza fechas relativas al momento de generación de la instalación, respetando las reglas temporales y operativas del sistema.

Genera variación en:

- Días de alta actividad.
- Días de baja actividad.
- Diferentes horarios de venta.
- Diferentes empleados.
- Diferentes turnos.
- Productos con distintas rotaciones.
- Compras en diferentes fechas.
- Ventas recurrentes.
- Devoluciones.
- Ajustes.
- Incidencias operativas.

Los datos deben parecer una operación real, no una colección de registros aleatorios.

### Reglas de consistencia

Asegúrate de que:

1. No existan ventas sin detalle.
2. No existan detalles sin encabezado.
3. Los totales coincidan con sus partidas, descuentos e impuestos.
4. Los pagos coincidan con el total de la venta, respetando anticipos o saldos cuando proceda.
5. Los movimientos de inventario coincidan con las operaciones que los generan.
6. Las existencias finales correspondan al historial de movimientos.
7. Las compras recibidas incrementen inventario conforme a las reglas del sistema.
8. Las devoluciones reviertan los movimientos correspondientes.
9. Las cancelaciones respeten las reglas de reversión.
10. Los movimientos de caja pertenezcan a turnos válidos.
11. Los cortes y cierres correspondan a las operaciones de cada turno.
12. Los saldos de cuentas por cobrar y pagar sean consistentes.
13. Los documentos mantengan estados válidos.
14. No existan referencias huérfanas.
15. No existan relaciones inconsistentes entre empresa, sucursal, caja y usuarios.

Si el sistema implementa auditoría, conserva los registros y la trazabilidad de las operaciones.

---

## 6. Fase 5. Generación mediante mecanismos reales del sistema

Prioriza utilizar los servicios, APIs, comandos, procesos de aplicación, migraciones y mecanismos de negocio existentes para generar los datos.

No introduzcas información directamente en tablas de operación cuando ello omita reglas de negocio, cálculos, movimientos relacionados, auditoría o validaciones.

Puedes utilizar inserciones controladas para catálogos y datos maestros cuando sea apropiado.

Para las operaciones transaccionales, utiliza preferentemente los flujos reales de negocio.

Si necesitas crear un generador automatizado:

- Debe ser reproducible.
- Debe poder ejecutarse desde cero.
- Debe ser idempotente o detectar explícitamente una ejecución previa.
- Debe registrar errores.
- Debe permitir validar los resultados.
- Debe poder ejecutarse nuevamente sin duplicar operaciones accidentalmente.
- Debe mantener el orden de dependencias.
- Debe generar información consistente.
- Debe funcionar con la versión actual del esquema.

Organiza el proceso en etapas:

1. Creación y configuración de empresa.
2. Creación de sucursal.
3. Catálogos.
4. Usuarios y empleados.
5. Roles y permisos.
6. Dispositivos.
7. Configuración operativa.
8. Proveedores y clientes.
9. Productos.
10. Inventario inicial.
11. Compras.
12. Ventas.
13. Movimientos complementarios.
14. Cortes y cierres.
15. Validaciones finales.

Ajusta el orden cuando las dependencias reales de la arquitectura lo requieran.

---

## 7. Fase 6. Base de datos exclusiva de pruebas

Genera una base de datos independiente, claramente identificada como entorno de pruebas.

Utiliza un nombre descriptivo, por ejemplo:

`refaccionaria_demo`

Adapta el nombre a las convenciones reales del proyecto.

Requisitos:

- No sobrescribir la base de datos de producción.
- No utilizar conexiones de producción.
- No modificar información real.
- No reutilizar secretos de producción.
- No incorporar credenciales reales.
- Mantener compatibilidad con las migraciones actuales.
- Incluir todos los datos ficticios necesarios.
- Mantener integridad referencial.
- Permitir restauración desde cero.
- Documentar el motor y versión compatibles.

Genera los archivos necesarios para distribuir la base de datos:

- Script de creación.
- Migraciones necesarias, si corresponde.
- Script de carga de datos.
- Archivo de respaldo completo, si el motor lo soporta.
- Script de restauración.
- Script de validación.

La base debe poder instalarse en una instancia limpia, siguiendo el procedimiento documentado.

---

## 8. Fase 7. Nueva instalación de pruebas para sucursales

Genera una instalación independiente, tomando como base la última versión funcional disponible.

No modifiques ni sustituyas el instalador de producción.

Crea una variante identificada como:

**INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN**

Debe contener:

- Aplicación frontend.
- Backend.
- Configuraciones de entorno de pruebas.
- Dependencias necesarias.
- Migraciones.
- Base de datos precargada.
- Archivos de configuración.
- Scripts de instalación.
- Scripts de restauración.
- Herramientas de validación.
- Documentación de instalación.

### Instalador

El instalador debe:

1. Verificar requisitos previos.
2. Comprobar las versiones compatibles.
3. Solicitar o identificar la ubicación de instalación.
4. Configurar el entorno de pruebas.
5. Instalar los componentes necesarios.
6. Crear o restaurar la base de datos de demostración.
7. Configurar la conexión entre backend y base de datos.
8. Aplicar las migraciones necesarias.
9. Validar la conexión.
10. Verificar que los datos iniciales estén disponibles.
11. Validar el funcionamiento básico.
12. Mostrar la URL o dirección de acceso.
13. Mostrar las credenciales iniciales de prueba.
14. Generar un registro de instalación.
15. Informar claramente si la instalación terminó correctamente o presentó errores.

Adapta este flujo a la arquitectura de despliegue y al instalador existente.

### Separación de instalaciones

La instalación de pruebas debe estar claramente diferenciada de la instalación productiva.

Incluye advertencias visibles para evitar confusiones.

No debe existir ninguna posibilidad de que el instalador de pruebas modifique, restaure o sobrescriba una base de datos productiva.

---

## 9. Fase 8. Validación funcional integral

Después de generar la base de datos y el instalador, realiza pruebas reales sobre la instalación resultante.

No consideres que el trabajo terminó porque los scripts se ejecutaron correctamente.

Instala el paquete en un entorno limpio o aislado y comprueba el funcionamiento de la aplicación.

### Pruebas de instalación

- Instalación desde cero.
- Restauración de base de datos.
- Conexión frontend-backend.
- Conexión backend-base de datos.
- Inicio de sesión.
- Acceso por roles.
- Autorización de dispositivos.
- Configuración de sucursal.
- Disponibilidad de catálogos.

### Pruebas de operación

- Abrir turno.
- Abrir caja.
- Registrar venta.
- Registrar pagos.
- Consultar comprobantes.
- Cancelar una venta, cuando esté permitido.
- Procesar una devolución.
- Registrar compra.
- Recibir mercancía.
- Consultar inventario.
- Registrar ajustes.
- Consultar kardex.
- Realizar corte de caja.
- Cerrar turno.
- Consultar reportes.
- Ejecutar las demás operaciones disponibles.

### Pruebas de integridad

Genera validaciones automáticas para comprobar:

- Integridad referencial.
- Consistencia de saldos.
- Consistencia de inventarios.
- Consistencia de caja.
- Consistencia de documentos.
- Consistencia de pagos.
- Consistencia de estados.
- Ausencia de duplicados indebidos.
- Ausencia de registros huérfanos.
- Coherencia entre encabezados y detalles.

### Pruebas de interfaz

Comprueba que:

- Los módulos muestran información.
- Los catálogos aparecen correctamente.
- Los filtros funcionan.
- Las búsquedas funcionan.
- Los formularios cargan los valores esperados.
- Los reportes muestran información.
- Los tableros reflejan los movimientos generados.
- Los usuarios solamente acceden a las funciones permitidas.

Si dispones de herramientas de automatización de interfaz, utilízalas para validar los flujos principales.

No marques como aprobada una prueba que no se haya ejecutado.

---

## 10. Fase 9. Escenarios de prueba especiales

Además del escenario operativo normal, incluye escenarios que permitan validar comportamientos excepcionales.

Ejemplos:

- Producto sin existencias.
- Existencias por debajo del mínimo.
- Producto inactivo.
- Venta con descuento.
- Venta con diferentes métodos de pago.
- Intento de operación sin permisos.
- Intento de operación con caja cerrada.
- Devolución parcial.
- Devolución total.
- Compra recibida parcialmente.
- Diferencia en corte de caja.
- Usuario inactivo.
- Dispositivo no autorizado.
- Intento de duplicar una operación.
- Error de conexión.
- Operación cancelada.

Respeta las validaciones reales del sistema. Los escenarios negativos deben probarse sin dejar información inconsistente en la base de datos.

Documenta cuáles son escenarios válidos, cuáles deben ser rechazados y cuál es el resultado esperado.

---

## 11. Fase 10. Documentación y entregables

Genera una carpeta independiente para la instalación de pruebas.

Utiliza una estructura semejante a la siguiente, adaptándola a la organización actual del repositorio:

`/dist/testing/`

- `installer/`
- `application/`
- `database/`
  - `backup/`
  - `scripts/`
  - `migrations/`
  - `seeders/`
- `configuration/`
- `validation/`
- `logs/`
- `documentation/`

Genera también los siguientes documentos:

### TEST_ENVIRONMENT_GUIDE.md

Explica cómo instalar, configurar, ejecutar y utilizar el entorno de pruebas.

### TEST_DATABASE_CATALOG.md

Documenta todas las tablas, catálogos y cantidades de registros generados.

### TEST_SCENARIOS.md

Describe los escenarios de operación incluidos.

### TEST_USERS_AND_ACCESS.md

Documenta los usuarios ficticios, roles, permisos y credenciales iniciales de demostración.

### TEST_INSTALLATION_GUIDE.md

Describe paso a paso el proceso de instalación.

### TEST_DATA_GENERATION.md

Explica cómo se construyeron los datos, cómo regenerarlos y cómo restaurar la base.

### TEST_VALIDATION_REPORT.md

Incluye los resultados de todas las validaciones ejecutadas, indicando:

- Pruebas ejecutadas.
- Pruebas aprobadas.
- Pruebas fallidas.
- Pruebas pendientes.
- Errores encontrados.
- Correcciones realizadas.
- Limitaciones conocidas.

### TEST_RELEASE_NOTES.md

Identifica la versión de aplicación, versión de esquema, fecha de generación y cambios de la instalación de pruebas.

---

## 12. Fase 11. Control de versiones y actualización

La instalación de pruebas debe estar vinculada a una versión específica del sistema.

Registra:

- Versión de frontend.
- Versión de backend.
- Versión del esquema de base de datos.
- Identificador del commit o versión Git.
- Fecha de generación.
- Versión del generador de datos.
- Versión del instalador.

Evita que una instalación generada con una versión anterior sea confundida con la última versión.

Diseña el proceso para que, cuando el sistema evolucione, sea posible generar una nueva instalación de pruebas actualizada.

El proceso debe permitir regenerar:

- La aplicación.
- El esquema.
- Los catálogos.
- Las configuraciones.
- Los movimientos.
- El respaldo de base de datos.
- El instalador.

No mantengas scripts de generación que dependan de estructuras obsoletas.

---

## 13. Estrategia de trabajo y coordinación de agentes

Utiliza las políticas de desarrollo ya establecidas en el proyecto:

- Spec-Driven Development.
- MP-OIR: máxima productividad y optimización inteligente de recursos.
- OCTEV: optimización de tokens, ejecución y validación.
- GICRAS: gestión inteligente del contexto y rotación de sesiones.

No reduzcas el número de agentes ni el trabajo paralelo por intentar ahorrar tokens.

Utiliza agentes especializados simultáneamente cuando las actividades sean independientes y existan contratos claros.

Distribuye las responsabilidades, por ejemplo:

- Agente coordinador: arquitectura, dependencias e integración.
- Agente de base de datos: esquema, catálogos, integridad y generación de datos.
- Agente backend: servicios, reglas de negocio y operaciones transaccionales.
- Agente frontend: interfaz, accesibilidad y validación de módulos.
- Agente de instalación: empaquetado y despliegue.
- Agente QA: escenarios, pruebas funcionales e integridad.

Cada agente debe tener responsabilidades y archivos claramente delimitados para evitar conflictos.

No permitas que varios agentes modifiquen simultáneamente los mismos archivos sin coordinación.

Mientras un agente trabaja en una actividad, los demás deben avanzar en tareas independientes.

El coordinador debe integrar los resultados, resolver incompatibilidades y garantizar que el paquete final corresponda a una sola versión coherente del sistema.

---

## 14. Restricciones obligatorias

1. No modificar funcionalidades productivas únicamente para facilitar la generación de datos.
2. No sobrescribir instaladores productivos.
3. No utilizar bases de datos reales.
4. No utilizar información personal real.
5. No crear módulos ficticios que no existan.
6. No omitir catálogos funcionales.
7. No generar movimientos transaccionales inconsistentes.
8. No insertar datos ignorando reglas de negocio críticas.
9. No marcar pruebas como aprobadas sin ejecutarlas.
10. No entregar solamente scripts sin un instalador funcional.
11. No entregar únicamente un respaldo de base de datos sin verificar su restauración.
12. No declarar terminado el trabajo mientras existan errores críticos.
13. No eliminar funcionalidades existentes para simplificar la instalación.
14. No modificar contratos o arquitectura sin documentar y justificar los cambios.
15. No utilizar secretos productivos en el paquete de demostración.

Si alguna característica no puede implementarse por limitaciones de la versión actual, documéntala claramente y entrega lo que sí sea posible sin simular que está terminada.

---

## 15. Criterios de aceptación

El proyecto se considerará terminado únicamente cuando se cumplan estas condiciones:

- [ ] Se auditó la última versión funcional.
- [ ] Se identificaron todos los módulos implementados.
- [ ] Todos los catálogos funcionales están poblados.
- [ ] Las configuraciones disponibles están aplicadas.
- [ ] Existe una empresa ficticia.
- [ ] Existe una sucursal completamente configurada.
- [ ] Existe al menos una caja operativa.
- [ ] Existen empleados y usuarios con roles diferentes.
- [ ] Existen turnos y movimientos de caja.
- [ ] Existe inventario coherente.
- [ ] Existen proveedores y clientes.
- [ ] Existen compras y recepciones.
- [ ] Existen ventas y diferentes métodos de pago.
- [ ] Existen devoluciones y cancelaciones cuando están soportadas.
- [ ] Se generaron los demás movimientos implementados.
- [ ] Los datos mantienen integridad referencial.
- [ ] Los saldos y movimientos son consistentes.
- [ ] Se generó una base de datos restaurable.
- [ ] Se generó una instalación independiente de pruebas.
- [ ] El instalador funciona desde un entorno limpio.
- [ ] La aplicación inicia correctamente.
- [ ] Los usuarios de demostración pueden ingresar.
- [ ] Se validaron los principales flujos operativos.
- [ ] Se generó el reporte de pruebas.
- [ ] Se documentaron las limitaciones.
- [ ] Se verificó que producción no fue afectada.

---

## 16. Instrucción final de ejecución

Comienza con la auditoría del proyecto y la identificación de las funcionalidades reales.

No empieces insertando registros ni creando scripts de datos sin haber comprendido primero el esquema, las reglas de negocio y las dependencias.

Después de la auditoría:

1. Diseña el escenario integral de la sucursal.
2. Define el volumen y variedad de datos.
3. Diseña el mecanismo de generación.
4. Implementa los datos y configuraciones.
5. Construye la base de datos.
6. Genera el instalador independiente.
7. Instala el paquete en un entorno limpio.
8. Ejecuta las pruebas funcionales y de integridad.
9. Corrige los errores encontrados.
10. Genera el paquete final y toda la documentación.

No te limites a presentar un plan de trabajo. Ejecuta las actividades y produce los entregables dentro del repositorio.

Si encuentras decisiones que requieren mi autorización, detén únicamente esa decisión y continúa con las actividades independientes que no estén bloqueadas.

**ENTREGABLE FINAL PRINCIPAL:**

Un paquete descargable, identificado como instalación de pruebas de sucursal, que incluya la última versión funcional de la aplicación y una base de datos ficticia completamente precargada, configurada, consistente y validada, de modo que pueda instalarse y utilizarse inmediatamente para probar la operación integral del sistema.

Al finalizar, proporciona la ruta exacta del instalador, el respaldo de base de datos, las credenciales de demostración, la versión utilizada, los resultados de validación y las instrucciones para su instalación.
Recomendaciones importantes para obtener un mejor resultado
Hay cinco aspectos que considero especialmente importantes para este proyecto:

1. Datos generados mediante las reglas reales: una venta debe descontar inventario, generar su pago y afectar la caja. No basta con insertar una venta en la tabla correspondiente.

2. Catálogos completos: además de tener registros, deben existir relaciones válidas entre marcas, categorías, productos, proveedores, unidades de medida, impuestos y demás catálogos implementados.

3. Base de datos reproducible: Claude debe poder regenerarla desde cero cuando cambie el sistema, sin tener que construirla manualmente otra vez.

4. Instalador independiente: debe existir una instalación de pruebas separada de producción. No recomiendo que el instalador de pruebas pueda seleccionar accidentalmente una conexión productiva.

5. Validación desde cero: el verdadero criterio de éxito es que otra persona pueda descargar el instalador, instalarlo en un equipo limpio, ingresar y comenzar a trabajar con la sucursal ficticia.

Una recomendación adicional: solicita que el paquete tenga dos modalidades de instalación: una instalación nueva con la base de datos precargada y una restauración de la base de pruebas para reinstalar rápidamente el escenario original después de realizar pruebas destructivas. Esto permitirá utilizar el mismo entorno repetidamente sin tener que reconstruir los datos manualmente.