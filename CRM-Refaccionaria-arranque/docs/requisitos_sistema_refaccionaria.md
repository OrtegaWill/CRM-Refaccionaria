# Sistema Integral para Refaccionarias

## Documento de visión, arquitectura y requisitos funcionales

**Versión:** 1.0\
**Fecha:** 22 de noviembre de 2026\
**Estado:** Base de requisitos para análisis, diseño y desarrollo

------------------------------------------------------------------------

## 1. Objetivo del proyecto

Desarrollar un sistema integral de gestión para una cadena de
refaccionarias, con capacidades similares a las plataformas
especializadas del sector, tomando como referencia funcional a Nexus
Autoparts, pero con arquitectura, código y modelo de datos propios.

El sistema deberá cubrir la operación comercial y administrativa de una
refaccionaria: catálogo especializado de autopartes, compatibilidad
vehicular, compras, proveedores, inventarios, transferencias, clientes,
cotizaciones, ventas, punto de venta, cajas, pagos, devoluciones,
facturación, reportes, seguridad y auditoría, nomina y recursos humanos

La primera etapa deberá operar completamente dentro de la red local de
cada sucursal. La arquitectura deberá permitir incorporar posteriormente
servicios centrales por internet, sincronización y administración
consolidada, sin tener que reescribir la aplicación ni hacer que las
ventas dependan de la nube.

## 2. Alcance inicial y crecimiento previsto

-   Primera configuración objetivo: **5 sucursales**.
-   Puntos de venta iniciales: **2 cajas por sucursal**, 3 puntos de mostrador, 10 cajas en
    total.
-   Crecimiento previsto: aproximadamente **6 a 20 sucursales**, con
    posibilidad de expansión posterior.
-   Usuarios estimados: aproximadamente **50 a 150**.
-   Cada sucursal tendrá inventario propio e independiente.
-   Las compras podrán administrarse de manera centralizada en la etapa
    de operación multi-sucursal
-   Cada sucursal deberá poder operar sus ventas locales aunque pierda
    la conexión a internet.
-   El sistema deberá contemplar la administración de múltiples empresas
    en caso de que el negocio lo requiera.

Las cantidades anteriores son parámetros de planeación, no límites
técnicos definitivos.

## 3. Principios de diseño obligatorios

1.  **Local-first:** la operación esencial de cada sucursal se ejecuta
    localmente.
2.  **Autonomía de sucursal:** las ventas y movimientos locales no
    dependen de que el portal central o internet estén disponibles.
3.  **API como frontera:** las cajas se comunican con la API local; no
    acceden directamente a la base de datos.
4.  **Separación de responsabilidades:** portal administrativo,
    backoffice operativo y punto de venta tendrán responsabilidades
    diferenciadas.
5.  **Nube opcional:** la sincronización central podrá habilitarse
    mediante configuración y despliegue de servicios, sin modificar el
    flujo básico de venta.
6.  **Consistencia transaccional:** una venta, sus partidas, pagos y
    movimientos de inventario deberán registrarse de forma atómica en la
    base local.
7.  **Trazabilidad:** las operaciones comerciales confirmadas no se
    borrarán físicamente; las correcciones se registrarán mediante
    cancelaciones, devoluciones o movimientos compensatorios.
8.  **Sincronización idempotente:** reenviar una operación no deberá
    duplicarla.
9.  **Seguridad por diseño:** credenciales protegidas, comunicación
    cifrada, permisos mínimos y auditoría.
10. **Evolución modular:** las integraciones externas y funciones
    avanzadas se incorporarán por fases.

## 4. Arquitectura tecnológica acordada

Portal administrativo
- Backend: Laravel 12 o 13 + PHP 8.3, Redis
- Frontend: Laravel + Inertia + Vue 3 
- Administración de empresas.
- Catálogo de sucursales.
- Usuarios, roles y permisos.
- Configuración de cajas.
- Reportes administrativos.
- Monitoreo y alertas
- etc.

App móvil/tablet
- PWA instalable en Androi

Servicios centrales
- API REST desarrollada en Laravel.
- Sincronización de información por eventos.
- Configuraciones centralizadas.
- Administración de dispositivos.
- MySQL como base de datos central.
-   Monitoreo, respaldos y registros.

Sucursales
- Angular/PWA
- API C# con ASP.NET Core Web API, API REST local
- MySQL local


### 4.1. Aplicación local por sucursal

Cada sucursal tendrá un equipo servidor local conectado a la red LAN y
compartido por sus dos cajas y equipos de mostrador

-   **Frontend:** Angular, con capacidades PWA donde sean apropiadas.
-   **Backend:** C# con ASP.NET Core Web API, API REST
-   **Base de datos:** MySQL.
-   **Servidor local:** mini PC o equipo dedicado con respaldo eléctrico
    y almacenamiento confiable.
-   **Cajas y equipos de mostrador:** equipos cliente que acceden a la aplicación y a la API
    por la red local.
-   **Periféricos:** impresora de tickets, lector de códigos de barras y
    terminal de pago, cajon de dinero, según compatibilidad.

Los equipos en sucursal utilizarán la misma API local y la misma base de datos de
su sucursal. La aplicación no debe depender de una conexión externa para
consultar el catálogo local, registrar una venta, cobrar por medios que
funcionen localmente y actualizar el inventario de esa sucursal.

### 4.2. Portal administrativo central

-   **Tecnología:** PHP + Laravel, Laravel REST API
-   **Hosting inicial previsto:** hosting compartido HostGator, PHP 8.3+, extensiones, tareas programadas,
    mySQL. Posible implementacion en un VPS
-   **Base de datos del portal:** MySQL
-   **Responsabilidad:** configuración y administración central, 
    procesamiento de las ventas solo cuando se active el modo emergencia por fallas en el servidor local, lo cual significa que las terminales se conectaran al servidor central para seguir vendiendo

El portal Laravel se comunicará con los servidores locales mediante API
HTTPS. No deberá abrir conexiones directas a las bases de datos MySQL
de las sucursales.


### 4.3. Diagrama lógico

```
                         PORTAL ADMINISTRATIVO
                         Laravel + MySQL
                         Hosting compartido
                                  |
                        SERVIDOR CENTRAL
                        onsolidación y sincronización de negocio
                                  |
                         API HTTPS versionada
                                  |
             +--------------------+--------------------+
             |                    |                    |
       SUCURSAL 1            SUCURSAL 2           SUCURSAL N
       Servidor local        Servidor local       Servidor local
       ASP.NET Core           ASP.NET Core         ASP.NET Core
       MySQL                    MySQL              MySQL
          |                      |                    |
       +--+--+                +--+--+              +--+--+
       |     |                |     |              |     |
     Caja 1 Caja 2           Caja 1 Caja 2         Caja 1 Caja 2
```
                

El portal administrativo y el futuro servidor central pueden desplegarse
en infraestructura distinta. No se debe asumir que el hosting compartido
de Laravel puede alojar servicios persistentes o procesos de
sincronización de larga duración.

## 5. Modos de operación

### 5.1. Etapa inicial: operación local

-   Cada sucursal opera con su servidor local.
-   La API y MySQL se ejecutan dentro de la sucursal.
-   Las cajas comparten la operación local.
-   La sincronización central está deshabilitada.
-   La configuración local permite operar sin contratar VPS.
-   Se realizan respaldos locales y copias externas cuando exista un
    medio seguro disponible.

### 5.2. Etapa futura: local con servicios web

-   Cada sucursal continúa utilizando su API y base local.
-   Se habilita la sincronización con servicios centrales por
    configuración.
-   La sucursal descarga cambios autorizados y envía operaciones
    pendientes.
-   El sistema central consolida información recibida.
-   La caída de internet no debe detener las ventas locales.
-   La interfaz informa cuándo se sincronizó por última vez y qué
    información puede estar desactualizada.

### 5.3. Fallas que deben distinguirse

**Falla de internet, con LAN y servidor local disponibles:** las cajas
siguen operando. Las operaciones quedan pendientes de sincronización.

**Falla del servidor local o de la LAN:** la arquitectura base no
garantiza por sí sola que ambas cajas continúen vendiendo. Se deberá
diseñar una estrategia adicional de contingencia, recuperación o
redundancia local. No se debe prometer continuidad ante este escenario
hasta implementarlo y probarlo.

## 6. Portal administrativo central: requisitos funcionales

El portal Laravel administrará la configuración global, las sucursales,
dispositivos, usuarios y estado de sincronización. No será requisito
para registrar ventas locales.

### 6.1. Empresa y sucursales

-   Registrar y editar datos de empresa.
-   Registrar, activar, suspender y dar de baja sucursales.
-   Asignar identificador único, dirección, teléfonos, horarios y
    responsable.
-   Asociar almacenes, servidores locales, cajas y usuarios.
-   Configurar parámetros globales y excepciones por sucursal.
-   Consultar estado de cada sucursal y última comunicación.
-   Mantener historial de cambios.

### 6.2. Cajas y dispositivos

-   Registrar terminales y asignar identificadores únicos.
-   Asociar cada caja con sucursal y servidor local.
-   Activar, bloquear, revocar o dar de baja dispositivos.
-   Registrar nombre, versión de aplicación, sistema operativo y estado.
-   Configurar periféricos soportados.
-   Consultar última actividad y última comunicación.
-   Gestionar credenciales de dispositivo de forma protegida y
    revocable.

### 6.3. Usuarios, roles y permisos

-   Crear, editar, bloquear y desactivar usuarios.
-   Asignar roles globales o por sucursal.
-   Definir permisos por módulo y acción.
-   Asignar usuarios a sucursales y cajas.
-   Administrar políticas de contraseña y autenticación.
-   Consultar historial de accesos y sesiones.
-   Gestionar autorizaciones para descuentos, cancelaciones,
    devoluciones y ajustes.
-   Distribuir cambios de permisos a sucursales.

Roles iniciales sugeridos:

-   Administrador del sistema.
-   Director.
-   Gerente de sucursal.
-   Encargado de compras.
-   Responsable de almacén.
-   Cajero.
-   Contador.
-   Auditor.

Los permisos locales se mantendrán disponibles durante una interrupción
de internet con base en la última configuración válida y su política de
vigencia. Los cambios remotos no podrán aplicarse en una sucursal
desconectada hasta que se comunique nuevamente.

### 6.4. Configuración general y parámetros

-   Moneda, zona horaria y formatos.
-   Impuestos y parámetros fiscales.
-   Tipos de pago habilitados.
-   Políticas de descuentos y autorizaciones.
-   Reglas de devolución y cancelación.
-   Parámetros de inventario mínimo y máximo.
-   Políticas de venta con stock insuficiente.
-   Configuración de tickets y datos comerciales.
-   Funciones habilitadas por empresa o sucursal.
-   Parámetros de sincronización.
-   Versionado, publicación y auditoría de configuraciones.

### 6.5. Habilitación de módulos

El portal deberá permitir activar capacidades de forma gradual, por
ejemplo:

-   Punto de venta local.
-   Sincronización central.
-   Compras centralizadas.
-   Inventario consolidado.
-   Transferencias entre sucursales.
-   Facturación electrónica.
-   Portal de consulta de inventario.
-   Integración con WhatsApp.
-   Analítica avanzada.

La habilitación de una función no deberá activar dependencias que
todavía no estén instaladas o configuradas.

### 6.6. Monitoreo de sucursales y sincronización

-   Consultar última conexión por sucursal y caja.
-   Consultar versión de configuración y aplicación.
-   Consultar operaciones pendientes.
-   Consultar errores y reintentos.
-   Identificar conflictos que requieren intervención.
-   Consultar confirmaciones de recepción.
-   Reintentar envíos de forma segura.
-   Mostrar antigüedad y frescura de los datos.
-   Diferenciar sucursal desconectada, sincronización atrasada y error
    de procesamiento.
-   Consultar historial de sincronizaciones.

### 6.7. Auditoría y mantenimiento

-   Historial de cambios administrativos.
-   Registro de actor, fecha, entidad y valores modificados.
-   Registro de activación y baja de dispositivos.
-   Alertas de errores repetitivos.
-   Estado de respaldos reportado por los agentes locales.
-   Administración de versiones de software.
-   Gestión y revocación de credenciales.
-   Registro de acciones sensibles.

## 7. Backoffice operativo de cada sucursal

El backoffice local deberá permitir administrar la operación comercial
de la sucursal incluso cuando no exista conexión a internet.

### 7.1. Catálogo de autopartes

Cada producto deberá poder almacenar, según aplique:

-   SKU interno.
-   Número de parte del fabricante.
-   Número OEM y números alternativos.
-   Códigos de barras y códigos secundarios.
-   Descripción corta y detallada.
-   Marca, fabricante, categoría y subcategoría.
-   Tipo de pieza, unidad y presentación.
-   Costo, precio, margen e impuestos.
-   Proveedor principal y proveedores alternativos.
-   Imágenes y documentos.
-   Peso y dimensiones cuando sean relevantes.
-   Estado: activo, descontinuado, sustituido.
-   Fechas de alta y modificación.

Funciones:

-   Alta, edición y consulta.
-   Búsqueda por SKU, número de parte, OEM, código de barras y
    descripción.
-   Importación masiva desde Excel/CSV.
-   Validación de duplicados.
-   Actualización de costos y precios.
-   Historial de cambios.
-   Gestión de equivalencias y sustituciones.

### 7.2. Compatibilidad vehicular

Modelo de compatibilidad que contemple:

-   Marca del vehículo.
-   Modelo.
-   Año o rango de años.
-   Motor, cilindrada y configuración.
-   Versión y submodelo.
-   Combustible y otros atributos técnicos relevantes.
-   Mercado o región cuando aplique.
-   Relación entre vehículo y producto.
-   Fuente y nivel de confianza del dato.

Funciones:

-   Buscar piezas por vehículo.
-   Consultar vehículos compatibles con una pieza.
-   Buscar por número OEM y equivalencias.
-   Mantener relaciones de sustitución entre números de parte.
-   Importar y validar catálogos de compatibilidad.
-   Preparar integración futura con VIN o placas mediante proveedores
    autorizados.

La compatibilidad no debe inferirse únicamente por descripción. El
sistema debe conservar la fuente de datos y permitir revisión humana.

### 7.3. Proveedores

-   Alta y edición de proveedores.
-   Datos fiscales y comerciales.
-   Contactos y direcciones.
-   Condiciones de pago y crédito.
-   Plazos de entrega.
-   Catálogo proveedor-producto.
-   Códigos y costos por proveedor.
-   Histórico de compras.
-   Evaluación de cumplimiento y tiempos de entrega.

### 7.4. Compras y abastecimiento

-   Solicitudes de compra.
-   Cotizaciones a proveedores.
-   Comparación de cotizaciones.
-   Órdenes de compra.
-   Autorizaciones por monto o rol.
-   Recepción total o parcial.
-   Diferencias entre pedido y recepción.
-   Mercancía pendiente de entrega.
-   Devoluciones a proveedor.
-   Notas de crédito.
-   Costos adicionales y fletes.
-   Sugerencias de resurtido por mínimos, máximos, rotación y tiempo de
    entrega.

En la etapa multi-sucursal, se deberá soportar compra centralizada y
distribución posterior a sucursales.

### 7.5. Almacenes e inventario

-   Almacenes y ubicaciones físicas.
-   Existencias por sucursal, almacén y producto.
-   Disponible, reservado, comprometido y en tránsito.
-   Entradas y salidas por motivos identificados.
-   Ajustes autorizados.
-   Kardex por producto.
-   Conteos físicos completos y cíclicos.
-   Diferencias de inventario.
-   Transferencias entre almacenes y sucursales.
-   Alertas de stock mínimo y máximo.
-   Productos sin movimiento y baja rotación.
-   Valuación del inventario con método de costo definido.
-   Auditoría de movimientos.

Reglas obligatorias:

-   La existencia no se modificará sin un movimiento asociado.
-   Los movimientos confirmados serán inmutables.
-   Las correcciones se registrarán mediante movimientos compensatorios.
-   Las transferencias tendrán estados de solicitada, autorizada,
    preparada, enviada, en tránsito, recibida parcial o totalmente y
    cerrada.
-   La mercancía en tránsito no se considerará disponible en destino
    hasta su recepción.
-   Las ventas offline se basarán en el inventario local conocido.
- Las ventas en negativo se permiten, y cuando ingrese existencia del producto se realice el ajuste correspondiente

### 7.6. Transferencias entre sucursales

-   Consultar existencias remotas con fecha de actualización.
-   Solicitar mercancía.
-   Autorizar solicitudes.
-   Preparar y despachar.
-   Registrar transporte y referencias.
-   Recibir parcial o totalmente.
-   Registrar faltantes y daños.
-   Consultar mercancía en tránsito.
-   Resolver diferencias y cerrar transferencias.

No se garantizará disponibilidad remota actualizada cuando una sucursal
esté desconectada.

### 7.7. Clientes y CRM

-   Clientes de mostrador, talleres, flotillas y empresas.
-   Datos de contacto y fiscales.
-   Historial de ventas, cotizaciones, devoluciones y facturas.
-   Listas de precios.
-   Descuentos y condiciones comerciales.
-   Límite de crédito.
-   Estado de cuenta y saldos.
-   Abonos y cobranza.
-   Vehículos relacionados con clientes, cuando aplique.
-   Notas comerciales y seguimiento.

### 7.8. Cotizaciones, pedidos y reservas

-   Cotizaciones de una o varias piezas.
-   Vigencia de precios.
-   Consulta de compatibilidad y stock.
-   Aplicación de descuentos autorizados.
-   Autorización de cotizaciones.
-   Conversión a pedido o venta.
-   Reservas de inventario.
-   Fecha prometida de entrega.
-   Surtido parcial.
-   Piezas pendientes de conseguir.
-   Liberación de reservas vencidas o canceladas.

### 7.9. Cuentas por cobrar y por pagar

**Cuentas por cobrar:**

-   Ventas a crédito.
-   Abonos parciales y totales.
-   Saldos pendientes.
-   Antigüedad de saldos.
-   Límites y vencimientos.
-   Estado de cuenta y seguimiento de cobranza.

**Cuentas por pagar:**

-   Documentos de proveedores.
-   Pagos parciales y totales.
-   Vencimientos.
-   Programación de pagos.
-   Notas de crédito y diferencias.
-   Reportes de obligaciones.

### 7.10. Precios, costos y promociones

-   Listas de precios.
-   Precio público, taller, mayoreo y distribuidor.
-   Márgenes mínimos.
-   Descuentos por producto, categoría o volumen.
-   Promociones con vigencia.
-   Historial de precios y costos.
-   Importación masiva de listas de proveedores.
-   Autorización de venta por debajo del margen.
-   Distribución de cambios a sucursales cuando exista sincronización.

### 7.11. Caja, tesorería y conciliación

-   Ingresos y egresos.
-   Retiros y depósitos.
-   Consolidación de cortes.
-   Diferencias de efectivo.
-   Resumen por medio de pago.
-   Reembolsos y devoluciones.
-   Conciliación de pagos.
-   Reportes por caja y sucursal.

### 7.12. Facturación electrónica y fiscal

Para México, el diseño deberá contemplar:

-   Integración con PAC.
-   CFDI 4.0 conforme a las disposiciones vigentes.
-   XML y representación PDF.
-   Facturación asociada a ventas.
-   Facturación global cuando corresponda.
-   Cancelaciones y motivos.
-   Notas de crédito.
-   Complementos de pago cuando apliquen.
-   Estados de timbrado y errores.
-   Relación entre comprobante y operación comercial.
-   Consulta e historial fiscal.

La venta local deberá poder registrarse sin internet. El timbrado que
requiera conexión se manejará como proceso pendiente, con estados y
controles para evitar duplicados. El flujo fiscal deberá validarse con
el PAC y asesoría contable/fiscal antes de producción.

### 7.13. Reportes locales

-   Ventas por día, periodo, caja, vendedor y producto.
-   Ventas por marca y categoría.
-   Margen por producto y venta.
-   Productos más vendidos y sin rotación.
-   Existencias y valuación.
-   Productos por agotarse.
-   Compras y desempeño de proveedores.
-   Pedidos y transferencias pendientes.
-   Cuentas por cobrar y vencidas.
-   Descuentos, devoluciones y cancelaciones.
-   Diferencias de caja.
-   Rendimiento de vendedores.
-   Estado de sincronización.

## 8. Punto de venta: requisitos funcionales

La interfaz de caja debe ser rápida, clara y enfocada en la atención de
mostrador. El cajero no debe necesitar navegar por los módulos
administrativos para realizar una venta.

### 8.1. Acceso y apertura

-   Inicio de sesión.
-   Identificación de sucursal, terminal y usuario.
-   Apertura de turno.
-   Captura de fondo inicial.
-   Consulta de turno activo.
-   Bloqueo por inactividad según política.
-   Autorización para acciones sensibles.

### 8.2. Búsqueda de autopartes

-   Por SKU.
-   Por número de parte.
-   Por OEM.
-   Por código de barras.
-   Por descripción.
-   Por marca y categoría.
-   Por equivalencia.
-   Por vehículo: marca, modelo, año, motor y versión.
-   Por VIN o placas cuando exista integración disponible.

El resultado mostrará descripción, imagen, marca, precio, existencia
local y equivalencias disponibles.

### 8.3. Venta de mostrador

-   Agregar productos por búsqueda o escáner.
-   Modificar cantidades.
-   Consultar precio, impuesto y total.
-   Asociar cliente.
-   Aplicar descuentos autorizados.
-   Validar existencia local.
-   Quitar partidas antes de confirmar.
-   Guardar cotización.
-   Dejar venta pendiente y recuperarla.
-   Convertir cotización en venta.
-   Confirmar transacción local.
-   Descontar inventario.
-   Registrar pago y movimiento.
-   Generar ticket.

### 8.4. Cobros

-   Efectivo y cálculo de cambio.
-   Tarjeta mediante terminal o integración disponible.
-   Transferencia bancaria.
-   Pagos combinados.
-   Pagos parciales cuando la política lo permita.
-   Crédito a clientes autorizados.
-   Descuentos especiales con autorización.
-   Registro de pagos pendientes, aprobados, rechazados y reembolsados.

No se considerará aprobado un pago electrónico solo porque se haya
iniciado la solicitud. Se requiere confirmación del proveedor o terminal
correspondiente.

### 8.5. Tickets, facturación y devoluciones

-   Imprimir o emitir ticket digital.
-   Consultar tickets anteriores.
-   Solicitar factura asociada a venta.
-   Consultar estado del CFDI.
-   Cancelar operación con autorización y motivo.
-   Devolución total o parcial.
-   Cambio de producto.
-   Reingreso de mercancía cuando corresponda.
-   Historial de autorizaciones.

Las ventas confirmadas no se borrarán físicamente.

### 8.6. Apartados y pedidos

-   Consultar stock local.
-   Solicitar piezas a otra sucursal.
-   Cotizar piezas agotadas.
-   Reservar mercancía disponible.
-   Registrar pedido pendiente.
-   Consultar entrega estimada.
-   Notificar disponibilidad.
-   Gestionar surtido parcial.

### 8.7. Control de caja

-   Entradas y salidas de efectivo.
-   Retiros parciales.
-   Abonos parciales.
-   Arqueo.
-   Conteo final.
-   Comparación de efectivo esperado y contado.
-   Registro de diferencias y observaciones.
-   Autorización de diferencias cuando corresponda.
-   Corte y cierre de turno.
-   Reapertura únicamente con autorización y auditoría.

### 8.8. Modo offline

-   Continuar ventas si internet no está disponible, siempre que LAN y
    servidor local funcionen.
-   Consultar catálogo y existencias locales.
-   Registrar transacciones en MySQL local.
-   Mantener cola de operaciones pendientes.
-   Mostrar estado de conectividad y sincronización.
-   Reintentar envíos al recuperar conexión.
-   Evitar duplicados mediante identificadores únicos.
-   Consultar tickets locales.
-   Informar cuando las consultas remotas no estén disponibles o estén
    desactualizadas.

## 9. Funciones avanzadas e integraciones futuras

Estas funciones se consideran ampliaciones por fases y pueden requerir
proveedores, licencias o costos adicionales.

### 9.1. Catálogo enriquecido

-   Integración con catálogos comerciales de autopartes.
-   Actualización de equivalencias y aplicaciones.
-   Datos OEM y aftermarket.
-   Información técnica y fotografías licenciadas.
-   Control de fuente, versión y vigencia de datos.

### 9.2. VIN y placas

-   Decodificación mediante proveedor externo.
-   Identificación de vehículo.
-   Búsqueda de piezas compatibles.
-   Registro de fuente y confiabilidad.
-   Validación por personal antes de confirmar compatibilidad.


### 9.4. WhatsApp

-   Atención automatizada.
-   Consulta de productos y disponibilidad.
-   Envío de imágenes y cotizaciones.
-   Seguimiento de pedidos.
-   Transferencia a un agente humano.
-   Registro de consentimiento y políticas de comunicación.

### 9.5. IA y reconocimiento visual

-   Interpretación de solicitudes escritas o habladas.
-   Reconocimiento orientativo de piezas por fotografía.
-   Sugerencia de posibles números de parte.
-   Asistencia a búsqueda de compatibilidad.
-   Revisión humana obligatoria antes de confirmar una pieza o
    aplicación.

### 9.6. Talleres y flotillas

-   Clientes empresariales.
-   Vehículos asociados.
-   Precios negociados.
-   Crédito y condiciones especiales.
-   Cotizaciones recurrentes.
-   Historial de mantenimiento o compras, si el alcance lo requiere.

### 9.7. Analítica avanzada

-   Rotación y obsolescencia.
-   Pronóstico de demanda.
-   Sugerencias de resurtido.
-   Rentabilidad por sucursal, categoría y producto.
-   Comparación de desempeño entre sucursales.
-   Alertas de anomalías y tendencias.

## 10. Requisitos de sincronización

La sincronización será un componente independiente y opcional,
habilitable cuando exista servidor central.

### 10.1. Identificación y trazabilidad

-   Identificador global único para cada operación.
-   Identificación de empresa, sucursal, servidor y terminal.
-   Fecha/hora local de creación y recepción.
-   Versión del esquema y del contrato API.
-   Correlación de eventos y solicitudes.
-   Estado de sincronización por operación.

### 10.2. Patrón Outbox/Inbox

-   La operación de negocio y su evento de salida se guardarán en la
    misma transacción local.
-   Un proceso independiente enviará eventos pendientes.
-   El servidor central registrará eventos recibidos con control de
    duplicados.
-   La respuesta de procesamiento se guardará localmente.
-   Los reintentos no deberán duplicar efectos comerciales.
-   Los errores permanentes se enviarán a una cola de revisión.

### 10.3. Estados sugeridos

-   Pendiente.
-   En proceso de envío.
-   Recibido por servidor central.
-   Procesado y confirmado.
-   Error temporal.
-   Error permanente.
-   En conflicto.
-   Requiere intervención.

### 10.4. Resolución de conflictos

-   Definir qué sistema es propietario de cada dato.
-   Catálogo y parámetros globales: autoridad central cuando se habilite
    esa administración.
-   Ventas y movimientos locales: se originan en la sucursal y se
    consolidan en central.
-   Inventario: se deriva de movimientos, no de sobrescritura de
    cantidades.
-   Precios: deben tener versión, vigencia y política de autoridad.
-   Crédito compartido: requiere reglas especiales para ventas offline.
-   No usar replicación bidireccional directa de tablas como mecanismo
    principal.
-   Toda resolución debe ser auditable.

### 10.5. Comunicación y seguridad

Ejemplos de endpoints futuros (contrato ilustrativo):

``` text
GET  /api/v1/branches/{branchId}/configuration
GET  /api/v1/branches/{branchId}/changes
POST /api/v1/synchronization/sales
POST /api/v1/synchronization/inventory
POST /api/v1/synchronization/acknowledgements
```

-   HTTPS obligatorio.
-   Autenticación de servidor/dispositivo.
-   Credenciales revocables.
-   Autorización por sucursal y recurso.
-   Protección contra repetición y duplicados.
-   Límites de solicitudes y validación de payloads.
-   Versionado de API.
-   No exponer MySQL a internet.
-   No guardar secretos en repositorios ni logs.

## 11. Requisitos no funcionales

### 11.1. Rendimiento

-   La interfaz de venta debe responder con rapidez en la LAN.
-   Búsquedas de catálogo deben contar con índices adecuados.
-   Evitar consultas costosas en cada pulsación.
-   Paginar resultados extensos.
-   Optimizar imágenes y mantener miniaturas.
-   Ejecutar pruebas de concurrencia con dos cajas por sucursal y
    crecimiento esperado.
-   Dimensionar el servidor según pruebas reales, no solo por número de
    usuarios registrados.

### 11.2. Disponibilidad y resiliencia

-   Operación de venta local independiente de internet.
-   Reinicio controlado de servicios.
-   Monitoreo de API, base de datos, disco y respaldos.
-   UPS para servidor local y equipo de red cuando sea viable.
-   Procedimiento documentado de recuperación.
-   Pruebas de corte de internet y restauración.
-   Estrategia específica para falla del servidor local.

### 11.3. Seguridad

-   Autenticación y autorización por roles y permisos.
-   Contraseñas con hash seguro.
-   HTTPS para comunicaciones remotas.
-   Firewall y acceso restringido a MySQL.
-   Secretos fuera del código fuente.
-   Auditoría de acciones sensibles.
-   Bloqueo y revocación de dispositivos.
-   Protección contra inyección SQL y validación de entradas.
-   Actualización de dependencias y sistema operativo.
-   Gestión de sesiones y cierre de sesión.
-   Protección de datos personales y fiscales.

### 11.4. Integridad de datos

-   Transacciones para operaciones compuestas.
-   Claves únicas e integridad referencial.
-   Identificadores globales para sincronización.
-   Movimientos de inventario auditables e inmutables.
-   Snapshot de descripción, precio, impuestos y datos relevantes en la
    venta.
-   Devoluciones relacionadas con venta original.
-   Idempotencia en solicitudes y sincronización.
-   Control de concurrencia al vender las últimas unidades.

### 11.5. Respaldo y recuperación

-   Respaldos automáticos de cada base local.
-   Copias externas cifradas cuando exista conectividad.
-   Retención definida y monitoreada.
-   Pruebas periódicas de restauración.
-   Respaldo de configuraciones, imágenes y documentos.
-   Procedimiento de recuperación ante daño o reemplazo del servidor.
-   Definición de objetivos RPO y RTO antes de producción.

### 11.6. Mantenibilidad

-   Código modular y capas bien definidas.
-   Contratos API documentados.
-   Migraciones versionadas de base de datos.
-   Pruebas unitarias, integración y aceptación.
-   Registro centralizado/local de errores.
-   Versionado coordinado de aplicación y esquema.
-   Instalación y actualización repetibles.
-   Ambientes separados de desarrollo, pruebas y producción.

## 12. Modelo de datos: dominios principales

El diseño físico del modelo se realizará posteriormente. Como mínimo, se
deberán considerar los siguientes dominios y entidades:

  -----------------------------------------------------------------------
  Dominio                             Entidades principales
  ----------------------------------- -----------------------------------
  Organización                        Empresa, Sucursal, Almacén,
                                      UbicaciónAlmacén

  Seguridad                           Usuario, Rol, Permiso, UsuarioRol,
                                      UsuarioSucursal

  Dispositivos                        ServidorSucursal,
                                      DispositivoSucursal, Terminal,
                                      CredencialDispositivo

  Catálogo                            Producto, Marca, Categoría,
                                      NúmeroParte, CódigoBarras,
                                      ImagenProducto

  Compatibilidad                      Vehículo, MarcaVehículo, Modelo,
                                      Motor, AplicaciónVehículo

  Equivalencias                       EquivalenciaParte,
                                      SustituciónParte,
                                      FuenteCompatibilidad

  Proveedores                         Proveedor, ContactoProveedor,
                                      ProveedorProducto

  Compras                             SolicitudCompra,
                                      CotizaciónProveedor, OrdenCompra,
                                      DetalleOrden, Recepción,
                                      DetalleRecepción

  Inventario                          Existencia, MovimientoInventario,
                                      Conteo, DetalleConteo

  Transferencias                      Transferencia,
                                      DetalleTransferencia,
                                      RecepciónTransferencia

  Ventas                              Venta, VentaDetalle, Pago,
                                      Devolución, DevoluciónDetalle

  Caja                                Caja, TurnoCaja, MovimientoCaja,
                                      CorteCaja

  Clientes                            Cliente, VehículoCliente,
                                      ListaPrecio, PrecioProducto

  Crédito                             CuentaPorCobrar, AbonoCliente,
                                      LímiteCrédito

  Finanzas                            CuentaPorPagar, PagoProveedor

  Fiscal                              ComprobanteFiscal, BitácoraFiscal,
                                      SolicitudTimbrado

  Pedidos                             Cotización, Pedido,
                                      ReservaInventario

  Sincronización                      EventoOutbox, EventoInbox,
                                      LoteSincronización,
                                      ConflictoSincronización

  Auditoría                           Auditoría, HistorialConfiguración,
                                      RegistroAcceso

  Administración central              ConfiguraciónGlobal,
                                      ConfiguraciónSucursal,
                                      VersiónConfiguración,
                                      MóduloHabilitado
  -----------------------------------------------------------------------

La lista es una base de análisis; las entidades se normalizarán,
ampliarán y relacionarán durante el modelado detallado.

## 13. Distribución de responsabilidades

  -----------------------------------------------------------------------
  Funcionalidad     Portal Laravel    Backoffice local  Punto de venta
                    central                             
  ----------------- ----------------- ----------------- -----------------
  Empresa y         Administración    Consulta de       No
  sucursales        global            configuración     

  Cajas y           Alta, bloqueo y   Registro y estado Identificación de
  dispositivos      revocación        local             terminal

  Usuarios y roles  Administración y  Aplicación de     Autenticación y
                    distribución      permisos locales  validación

  Parámetros        Define y publica  Aplica            Consulta
  globales                            configuración     parámetros
                                                        necesarios

  Catálogo          Administración    Alta y            Búsqueda y
                    central futura    mantenimiento     consulta
                                      operativo         

  Compatibilidad    Distribuye datos  Administración y  Consulta
                    cuando aplique    validación        

  Proveedores y     Visión            Operación         No
  compras           consolidada                         
                    futura                              

  Recepciones       Seguimiento       Operación         No
                    futuro                              

  Inventario        Consolidación     Administración    Consulta y
                    futura            local             descuento por
                                                        venta

  Transferencias    Supervisión       Solicitud,        Consulta o
                    futura            despacho y        solicitud básica
                                      recepción         

  Clientes y        Consolidación     Administración    Venta, consulta y
  crédito           futura                              abonos permitidos

  Cotizaciones y    Consulta futura   Administración    Generación y
  pedidos                                               seguimiento

  Ventas            Consulta          Consulta y        Registro y cobro
                    consolidada       administración    
                    futura                              

  Devoluciones      Consulta futura   Administración    Captura
                                                        autorizada

  Caja y cortes     Consolidación     Supervisión       Apertura,
                    futura                              movimientos y
                                                        cierre

  CFDI              Configuración y   Seguimiento       Solicitud y
                    supervisión                         emisión permitida

  Reportes          Globales con      Reportes de       Resumen de turno
                    datos             sucursal          
                    sincronizados                       

  Sincronización    Configuración y   Agente local      Estado visible
                    monitoreo                           

  Integraciones     Configuración de  Operación cuando  Funciones
  avanzadas         credenciales y    aplique           habilitadas
                    servicios                           
  -----------------------------------------------------------------------

## 14. Plan de desarrollo recomendado

### Fase 0. Análisis y diseño

-   Levantamiento de procesos actuales.
-   Definición de reglas comerciales.
-   Catálogo de módulos, pantallas, permisos y acciones.
-   Diseño conceptual y lógico de base de datos.
-   Definición de contratos API.
-   Definición de estrategia offline y sincronización.
-   Prototipo UX/UI del POS y backoffice.

### Fase 1. Núcleo local

-   Estructura de solución Angular y ASP.NET Core.
-   Configuración MySQL y migraciones.
-   Autenticación y autorización local.
-   Empresa, sucursal, cajas y usuarios locales.
-   Catálogo de productos y códigos.
-   Clientes y proveedores.
-   Inventario y movimientos.
-   Compras y recepciones.
-   POS, pagos, tickets y cortes.
-   Devoluciones y auditoría.
-   Respaldos y recuperación.
-   Pruebas con dos cajas concurrentes.

### Fase 2. Backoffice ampliado

-   Compatibilidad vehicular.
-   Equivalencias y sustituciones.
-   Cotizaciones, pedidos y reservas.
-   Transferencias.
-   Crédito y cobranza.
-   Cuentas por pagar.
-   Precios y promociones.
-   Reportes y tableros.
-   Integración fiscal según prioridad y disponibilidad del PAC.

### Fase 3. Portal administrativo Laravel

-   Empresa y sucursales.
-   Dispositivos y cajas.
-   Usuarios, roles y permisos.
-   Configuración versionada.
-   Habilitación de módulos.
-   Monitoreo y auditoría.
-   API de configuración.
-   Pruebas de distribución de configuración a una sucursal.

### Fase 4. Sincronización central

-   Despliegue de API y base central.
-   Identificadores globales.
-   Outbox/Inbox.
-   Reintentos e idempotencia.
-   Sincronización de catálogo y configuración.
-   Envío de ventas y movimientos.
-   Resolución de conflictos.
-   Reportes consolidados.
-   Compras y transferencias centralizadas.

### Fase 5. Integraciones y capacidades avanzadas

-   Catálogo comercial externo.
-   VIN/placas.
-   WhatsApp.
-   IA y reconocimiento visual.
-   Analítica y pronóstico de demanda.
-   Integraciones contables adicionales.

## 15. Criterios mínimos de aceptación

Antes de considerar lista la primera versión local:

1.  Dos cajas pueden operar simultáneamente contra una misma API y base
    local.
2.  Una venta registra cabecera, partidas, pagos y movimientos de
    inventario en una transacción consistente.
3.  No se puede vender más inventario del disponible sin una regla y
    autorización explícitas.
4.  Las ventas confirmadas no se eliminan físicamente.
5.  Los tickets y ventas pueden consultarse localmente.
6.  Los cortes de caja cuadran los importes por medio de pago y muestran
    diferencias.
7.  Los permisos impiden ejecutar operaciones no autorizadas.
8.  Un corte de internet no interrumpe la venta local.
9.  Al recuperar conexión, las operaciones pendientes se sincronizan sin
    duplicados.
10. Una falla de sincronización no elimina ni revierte una venta local
    confirmada.
11. Se puede restaurar un respaldo en un equipo de prueba.
12. Los cambios de configuración quedan auditados.
13. El sistema identifica claramente datos locales, datos sincronizados
    y datos remotos desactualizados.
14. Se documenta y prueba el procedimiento de reemplazo o recuperación
    del servidor local.

## 16. Decisiones pendientes que deben cerrarse

Antes de construir el modelo físico y desarrollar todos los módulos, se
deben confirmar:

-   Fuente inicial del catálogo de autopartes y compatibilidad
    vehicular: inventario local
-   Método de costeo de inventario: promedio ponderado 
-   Política de crédito: compartido por empresa.
-   Reglas de venta cuando no hay existencia: Permitir ventas en negativo solo si confirmaste que existen fisicamente las piezas solicitadas. Esto seria conveniente que se active este comportamiento a traves de un parametro de configuración de ventas.
-   Políticas de apartados y vigencia de reservas.
-   Política de precios y descuentos.
-   Medios de pago y terminales que se utilizarán.
-   PAC y alcance fiscal.
-   Política de devoluciones, garantías y productos eléctricos o
    especiales: 2 semanas
-   Necesidad de contingencia si falla el servidor local.
-   Objetivos RPO/RTO y retención de respaldos.
-   Reglas para transferencias y compras centralizadas.
-   Proveedor y alcance de integraciones externas.
-   Plan de crecimiento y dimensionamiento de infraestructura.

## 17. Consideraciones y límites del alcance

-   La arquitectura descrita es una propuesta funcional y técnica; no
    implica que todas las integraciones estén contratadas o disponibles.
-   La similitud con Nexus Autoparts se refiere a cobertura funcional
    del negocio, no a copiar software, interfaces, bases de datos o
    contenido propietario.
-   Catálogos comerciales, datos de compatibilidad, decodificación VIN,
    WhatsApp y timbrado fiscal pueden implicar licencias,
    cuotas y condiciones de terceros.
-   La disponibilidad offline cubre la pérdida de internet mientras la
    LAN y el servidor local funcionen. La falla del servidor local
    requiere una solución adicional.
-   La configuración central no se aplica instantáneamente a sucursales
    desconectadas.
-   Los precios, impuestos, reglas fiscales y obligaciones deberán
    revisarse con proveedores y asesores competentes antes de
    producción.
-   El tamaño de VPS, servidor local y base de datos deberá definirse
    con pruebas de carga, volumen de catálogo, ventas, retención y
    concurrencia.

------------------------------------------------------------------------

## 18. Resultado esperado

El resultado será una plataforma propia para refaccionarias, modular y
escalable, que permita:

-   Operar cada sucursal de manera autónoma.
-   Atender dos cajas o más por sucursal.
-   Administrar un catálogo especializado de autopartes y compatibilidad
    vehicular.
-   Controlar compras, proveedores, inventarios, clientes, ventas y
    finanzas.
-   Mantener trazabilidad de operaciones y existencias.
-   Continuar vendiendo durante fallas de internet.
-   Administrar remotamente sucursales, usuarios y dispositivos mediante
    un portal web.
-   Incorporar servicios centrales y consolidación cuando el negocio lo
    requiera.
-   Integrar gradualmente canales digitales, fiscalidad, automatización
    e inteligencia artificial.

**Decisión arquitectónica base:** Angular + ASP.NET Core Web API +
MySQL por sucursal, con 8 dispositivos conectadas a la API local; portal
administrativo Laravel + MySQL en hosting compartido; y  API
central + MySQL en VPS. La operación local seguirá siendo la base del
sistema, mientras que la conectividad y sincronización central serán
capacidades adicionales configurables.
