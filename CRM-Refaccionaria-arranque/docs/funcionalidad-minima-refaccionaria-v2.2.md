# Funcionalidad mínima — Sistema de Refaccionaria (v2.2)

Lista de la funcionalidad del sistema, los módulos de los que consta y las opciones que contiene cada módulo y orden de desarrollo por prioridad en 7 olas.

- **Versión:** v2.2 — 2026-11-27
- **Fuentes:** FRD Nexus Autoparts (https://nexusautoparts.com.mx/), Requisitos Sistema Integral para Refaccionarias; SIRE ERP (https://www.sire.com.mx/index.html) — software para talleres, software para refaccionarias, módulo de órdenes de servicio y ERP general
- **Estilo:** solo lista, sin explicaciones

**Cómo leer la marca de cada módulo**

- **Mínimo (MVP):** debe estar en la primera versión. Una sucursal: catálogo + punto de venta + inventario + facturación.
- **Posterior:** no va en la primera versión. Se lista solo para delimitar el alcance completo.
- **Posterior — Fase 2 taller:** posterior, el taller es central para el cliente (Juquilita).
- **Prioridad (P0–P6):** orden de desarrollo para arrancar operaciones lo antes posible, por dependencia entre módulos; ver sección 14.

## 1. Funcionalidad del sistema

- Identificar la parte correcta por vehículo: marca, modelo, año y motor
- Buscar por número de parte OEM, SKU, código de barras, VIN, placa y texto libre
- Mostrar compatibilidad vehicular y referencias cruzadas (equivalencias)
- Consultar existencia por sucursal y bodega
- Cotizar y convertir la cotización en venta sin recapturar
- Vender en mostrador, cobrar y cortar caja
- Controlar inventario con movimientos, traspasos, apartados y toma física
- Comprar a proveedores y registrar entradas
- Facturar con CFDI 4.0: factura individual, factura global y nota de crédito
- Administrar clientes, vehículos del cliente, precios y crédito
- Administrar usuarios, roles, permisos y bitácora
- Operar varias sucursales y vender sin internet (posterior)
- Concebir la base de datos como multi-empresa y multi-sucursal desde el día 1
- Vender partes usadas (posterior)
- Cotizar por WhatsApp con agente de IA (posterior)
- Administrar órdenes de servicio de taller: recepción, diagnóstico, reparación y entrega (posterior — Fase 2 taller)
- Llevar expediente e historial de mantenimiento por unidad: VIN, placa o cliente (posterior — Fase 2 taller)
- Capturar evidencia fotográfica y enviar diagnóstico y presupuesto por WhatsApp (posterior — Fase 2 taller)
- Llevar contabilidad general con pólizas automáticas desde ventas, compras y facturación (posterior)
- Vender en tienda en línea propia, sincronizada con inventario, precios y pedidos (posterior)
- Operar inventarios y consultar el negocio desde app móvil (posterior)
- Consultar ventas, inventarios, existencias bajas, cartera y precios por WhatsApp con asistente gerencial (posterior)
- Administrar la configuración principal en línea por portal central, con sincronización y consolidación de toda la cadena (posterior)
- Generar reportes y tableros por área: ventas, inventarios, facturación, contabilidad y taller (posterior, en parte)

## 2. Módulos del sistema

| Módulo | Alcance | Prioridad |
| --- | --- | --- |
| M-02 Catálogo OEM de aplicaciones | Mínimo (MVP) | P1 |
| M-03 Catálogo local / aftermarket | Mínimo (MVP) | P1 |
| M-04 Buscador inteligente | Mínimo (MVP) | P1 |
| M-05 Navegación vehicular guiada | Mínimo (MVP) | P1 |
| M-06 Ficha de parte y compatibilidad | Mínimo (MVP) | P1 |
| M-10 Punto de venta (POS) | Mínimo (MVP) | P2 |
| M-11 Inventario y almacenes | Mínimo (MVP) | P2 |
| M-12 Facturación CFDI 4.0 | Mínimo (MVP) | P2 |
| M-17 Panel administrativo y catálogos maestros | Mínimo (MVP) | P0 |
| M-18 Clientes, cuentas y permisos | Mínimo (MVP) | P0 |
| M-01 Portal público y oferta comercial | Posterior | P6 |
| M-07 Disponibilidad en red | Posterior | P3 |
| M-08 Cotización asistida (WhatsApp) | Posterior | P3 |
| M-16 Offline-first y hardware local | Posterior | P3 |
| M-09 Partes usadas y reconstruidas | Posterior | P6 |

| M-15 Multi-sucursal, flotillas y contabilidad | Posterior | P6 |
| M-13 Agente de IA en WhatsApp | Posterior | P6 |
| M-19 Taller y Órdenes de Servicio | Posterior — Fase 2 taller | P4 |
| M-20 Expediente por Unidad e Historial | Posterior — Fase 2 taller | P4 |
| M-21 Diagnóstico, Evidencia y WhatsApp (taller) | Posterior — Fase 2 taller | P4 |
| M-22 Contabilidad general con pólizas automáticas | Posterior | P5 |
| M-23 Tienda en línea / E-commerce propio | Posterior | P5 |
| M-24 App móvil operativa | Posterior | P5 |
| M-25 Asistente gerencial por WhatsApp (similar a SIREBot) | Posterior | P5 |
| M-26 Portal Administrativo Central y Sincronización | Posterior | P5 |

## 3. Módulos mínimos (MVP) y sus opciones

### 3.1 M-02 Catálogo OEM de aplicaciones

- Seleccionar región: MX
- Consultar árbol vehicular: marca, modelo, año, motor
- Consultar categorías, grupos y tipos de parte
- Listar partes OEM aplicables a una combinación exacta vehículo-motor
- Consultar número OEM de cada parte
- Importar el catálogo por paquetes versionados
- Reimportar sin duplicar; una versión parcial no queda activa

### 3.2 M-03 Catálogo local / aftermarket

- Dar de alta y editar parte comercial: SKU interno único, código de barras, nombre comercial
- Asignar marca de parte (fabricante aftermarket / OEM)
- Asignar tipo de parte, unidad y costo de referencia
- Registrar números alternos de la parte
- Vincular una parte comercial a uno o varios números OEM
- Ofrecer varias opciones comerciales para un mismo OEM: original, OEM y genérica
- Activar y desactivar partes comerciales
- Registrar historial de precios de compra por proveedor
- Sugerir margen por proveedor

### 3.3 M-04 Buscador inteligente

- Buscar por número de parte con normalización: mayúsculas, sin guiones ni espacios
- Buscar por VIN de 17 caracteres, sin I, O ni Q
- Buscar por placa mexicana
- Buscar por texto libre: nombre de parte, categoría y sinónimos del giro (balata, rótula, mangueta)
- Buscar por código de barras en mostrador, directo al SKU comercial
- Mostrar sugerencias al escribir
- Desambiguar coincidencias múltiples por marca de parte
- Priorizar partes aplicables al vehículo en contexto
- En cero resultados: quitar filtro de motor, buscar referencia cruzada o derivar a cotización

### 3.4 M-05 Navegación vehicular guiada

- Paso 1: Marca
- Paso 2: Modelo
- Paso 3: Año
- Paso 4: Motor (obligatorio antes de listar partes dependientes de versión)
- Paso 5: Categoría
- Paso 6: Grupo
- Paso 7: Tipo de parte
- Paso 8: Partes
- Filtrar cada nivel según el nivel anterior
- Retroceder un nivel sin perder los anteriores
- Reiniciar modelo y año al cambiar de región

### 3.5 M-06 Ficha de parte y compatibilidad

- Mostrar nombre de la parte y número OEM / SKU
- Mostrar categoría, grupo y tipo de parte
- Mostrar aplicaciones vehiculares confirmadas por tabla de aplicaciones
- Mostrar alternativas y referencias cruzadas
- Distinguir posición y lado: delantera/trasera, izquierda/derecha
- Marcar como «verificar» la parte sin aplicación confirmada para el vehículo en contexto
- Mostrar sustituto vigente de una parte descontinuada
- Mostrar bloque de disponibilidad
- Derivar a cotización cuando no hay existencia

### 3.6 M-10 Punto de venta (POS)

- Buscar parte por escáner, número de parte, vehículo o texto
- Agregar líneas de venta con cantidad
- Validar existencia antes de cobrar
- Resolver faltante: venta parcial, traspaso de otra sucursal o faltante con anticipo
- Bloquear venta en negativo sin permiso expreso y registro
- Aplicar en automático el porcentaje de descuento del cliente asociado a la venta, sobre el precio de lista por tipo de cliente
- Aplicar descuento manual dentro del límite del rol; excederlo pide autorización registrada
- Descuentos no acumulables: por línea solo se aplica 1 descuento; evaluar los aplicables (por cliente, por producto, por categoría, por volumen, promoción vigente, manual) y aplicar solo el mayor porcentaje; nunca se suman
- Bloquear un segundo descuento en la misma línea una vez aplicado el primero
- Si el precio resultante queda por debajo del margen mínimo, pedir autorización registrada
- Registrar en cada línea: tipo de descuento aplicado, porcentaje aplicado, monto del descuento y autorizador cuando aplique
- Registrar precio distinto al de lista con motivo y autorizador
- Cobrar en efectivo, tarjeta, transferencia bancaria o cobro mixto
- Generar folio consecutivo por sucursal y serie
- Descontar inventario al momento del cobro, en la bodega correcta
- Emitir nota de venta o factura CFDI
- Devolver por folio de venta, con regreso a inventario
- Reimprimir ticket o nota
- Cortar caja por usuario y turno, con diferencias registradas
- Operar con teclas rápidas: buscar, cotizar, cobrar, facturar
- Cobrar una orden de servicio cerrada sin recapturar líneas (refacciones + mano de obra)

### 3.7 M-11 Inventario y almacenes

- Registrar movimientos sin editarlos ni borrarlos; un error se compensa con movimiento contrario referenciado
- Entrada por compra
- Entrada por traspaso
- Entrada por devolución
- Salida por venta
- Salida por traspaso
- Salida por merma
- Ajuste por toma física
- Apartado y liberación de apartado
- Calcular existencia como saldo por parte, sucursal y bodega; nunca como campo editable
- Asignar ubicación por Bodega → Zona → Pasillo → Anaquel/Rack → Nivel → Posición 
- Definir stock mínimo y punto de reorden por parte y sucursal
- Alertar stock bajo y sugerir compra o traspaso desde sucursal con excedente
- Sugerir reorden automático por stock mínimo y máximo por tienda
- Pronosticar inventario por demanda (forecast)
- Hacer toma física ciega por zona
- Aplicar diferencias de toma física solo con autorización y folio
- Consultar kardex por parte, bodega y fecha
- Registrar costo promedio o último costo por empresa
- Dar de alta proveedores: nombre, RFC, días de crédito y contactos
- Registrar compra con folio, proveedor y líneas (parte, cantidad, costo); al recibirla, genera entradas
- Registrar traspaso con folio y estados: solicitado, en tránsito, recibido; salida en origen y entrada en destino
- Reservar o descargar refacciones e insumos al agregarlos a una orden de servicio
- Descontar piezas y fluidos asignados a la orden al autorizarse o al cerrar la orden

### 3.8 M-12 Facturación CFDI 4.0

- Capturar datos fiscales del cliente: RFC, razón social, régimen, código postal fiscal y uso de CFDI
- Validar datos fiscales contra constancia de situación fiscal
- Timbrar factura individual desde la venta, vía PAC
- Asignar clave de producto/servicio y unidad del SAT por tipo de parte
- Entregar PDF y XML de la factura
- Ligar cada CFDI al folio de venta; un folio se factura una sola vez
- Generar factura global de público en general por periodo
- Generar nota de crédito por devolución de venta facturada
- Cancelar CFDI con motivo y, en su caso, con CFDI de sustitución
- Enviar factura por correo
- Permitir imprimir la factura del cliente
- Mantener cola de timbrado pendiente para ventas hechas sin internet
- Emitir ticket con código QR para autofacturación del cliente
- Emitir complementos de pago
- Facturar una orden de servicio cerrada con un clic, incluyendo mano de obra y piezas

### 3.9 M-17 Panel administrativo y catálogos maestros

- Dar de alta empresa, sucursales, bodegas y cajas
- Definir series de folios por sucursal
- Importar y versionar el catálogo de aplicaciones
- Administrar partes comerciales y referencias cruzadas
- Administrar listas de precios
- Definir precios por tipo de cliente: mostrador, taller, flotilla y mayoreo
- Aplicar listas de precios especiales según el perfil del cliente
- Definir precios en MXN, con IVA incluido o desglosado según configuración
- Aplicar cambios de precio solo a ventas nuevas; cotizaciones vigentes y ventas históricas no cambian
- Configurar parámetros fiscales
- Configurar parámetros de sincronización
- Consultar bitácora de cambios y acciones
- Consultar tableros de BI: márgenes de utilidad por marca y línea
- Consultar reportes por área: ventas, inventarios, facturación, contabilidad y taller, con exportación a Excel y PDF
- Administrar catálogo de servicios de taller: servicio, precio de mano de obra y tiempo estimado
- Definir precio mínimo de mano de obra por servicio del catálogo

### 3.10 M-18 Clientes, cuentas y permisos

- Dar de alta cliente de mostrador y cliente de crédito
- Asignar porcentaje de descuento por cliente para ventas en POS, con vigencia y tope máximo
- Registrar datos fiscales del cliente
- Registrar vehículos del cliente: vehículo, VIN y placas
- Dar de alta usuarios internos
- Asignar rol: cajero, vendedor, almacenista, administrador
- Definir permisos por acción sensible: descuento, precio, cancelación y ajuste de inventario
- Exigir autorización registrada para acciones fuera de política
- Registrar en bitácora quién hizo qué y cuándo
- Consultar historial de compras del cliente
- Administrar líneas de crédito a talleres y flotillas: límite, saldo y bloqueo automático por vencimiento
- Consultar expediente e historial de cada vehículo del cliente (ver M-20)
- Consultar garantías activas del cliente (ver M-20)

### 3.11 Fundación previa a los módulos mínimos

- Empresa, sucursal, bodega y caja creadas con folios sin colisiones
- Usuarios, roles y permisos activos antes de vender
- Catálogo importado y taxonomía vehicular cargada
- Índices de búsqueda por número normalizado, compatibilidad y movimientos

## 4. Módulos posteriores (M-01 a M-18) y sus opciones

### 4.1 M-01 Portal público y oferta comercial

- Página principal pública del sistema
- Entrada pública al catálogo y a la vitrina de usados
- Publicación de planes y funciones para captar refaccionarias cliente

### 4.2 M-07 Disponibilidad en red

- Mostrar número de bodegas con existencia de una parte
- Mostrar existencia por sucursal y bodega
- Mostrar sucursal más cercana con existencia
- Derivar a la refaccionaria más cercana cuando hay 0 bodegas
- Ofrecer traspaso con tiempo estimado cuando la existencia está en otra sucursal
- Crear apartado desde cotización o POS, con vigencia y folio

### 4.3 M-08 Cotización asistida (WhatsApp)

- Cotizar desde la ficha por WhatsApp, con la parte precargada (nombre y número)
- Confirmar vehículo, cantidad y entrega en la conversación
- Emitir cotización con folio, precio, vigencia y condiciones
- Guardar el vehículo para el que se cotizó
- Cotizar parcial más faltante con fecha cuando la cantidad supera la existencia
- Convertir cotización aceptada en venta o pedido sin recapturar líneas
- Cotizar desde un diagnóstico de taller, con fotos y desglose de trabajos (ver M-21)

### 4.4 M-16 Offline-first y hardware local

- Vender sin internet: catálogo y existencia locales
- Generar folio provisional offline, reconciliable al sincronizar sin duplicar folio ni timbrado
- Sincronizar en orden al recuperar conexión: inventario, ventas, cotizaciones y timbrado pendiente
- Reportar conflictos de existencia sin ocultarlos
- Actualizar catálogo por paquetes versionados en horas de baja operación
- Operar en PWA, Android y modo kiosko
- Conectar escáner, impresora de tickets, cajón y terminal
- Usar equipo local tipo Mini Rack: mini PC con POS, switch, access point, UPS y rack

### 4.5 M-09 Partes usadas y reconstruidas

- Crear vitrina por tienda: yonke, deshuesadero o refaccionaria
- Publicar pieza usada con fotos, precio y existencia unitaria
- Registrar grado de condición en escala A-D, declarado por la tienda
- Registrar vehículo donador: marca, modelo, año y VIN si existe
- Distinguir pieza usada de pieza reconstruida, con proceso y núcleo/casco si aplica
- Aplicar garantía propia de usados, impresa en la nota
- Retirar la pieza de todos los canales al venderse: es ejemplar único


### 4.7 M-15 Multi-sucursal, flotillas y contabilidad

- Operar red de sucursales y bodegas
- Traspasar inventario entre sucursales
- Definir precios por sucursal dentro de la política de la empresa
- Consultar existencia propia en detalle y la de la red en consulta
- Administrar cuentas de flotilla con crédito y límite
- Registrar consumo por vehículo de la flotilla
- Facturar flotillas de forma consolidada
- Generar contabilidad automática básica desde ventas, compras y facturación
- Cotizar envíos con paquetería para venta en línea
- Consolidar expediente por flotilla corporativa (ver M-20)
- Programar mantenimiento preventivo por unidad de la flotilla (ver M-20)

### 4.8 M-13 Agente de IA en WhatsApp

- Atender consultas de autopartes 24/7 por WhatsApp
- Emitir cotizaciones desde la conversación, como cotización normal del sistema
- Identificar pieza por foto
- Transcribir notas de voz
- Pedir datos mínimos del vehículo antes de cotizar: marca, modelo, año y motor
- Cotizar precio cerrado solo con aplicación confirmada
- Escalar a humano ante ambigüedad o pieza no identificada
- Enviar catálogos y cotizaciones por el mismo canal
- No confundir con M-25: M-13 atiende al cliente final; M-25 consulta el negocio para el dueño o gerente

## 5. Módulos nuevos de taller SIRE ERP (M-19 a M-21)

Fuente: SIRE ERP, software para talleres y módulo de órdenes de servicio. Flujo: Recepciona, Notifica, Repara, Entrega.

### 5.1 M-19 Taller y Órdenes de Servicio

- Abrir orden de servicio con folio consecutivo
- Registrar datos de la unidad: vehículo, VIN, placa, kilometraje y horas de uso
- Registrar nivel de gasolina y condiciones físicas iniciales
- Registrar fallas reportadas por el cliente
- Registrar trabajos autorizados por el cliente
- Generar ficha de ingreso del vehículo, maquinaria o equipo
- Aplicar checklist dinámico de recepción, personalizable por tipo de equipo
- Registrar inventario de recepción: herramienta, llanta de refacción y pertenencias
- Capturar firma digital del cliente en tableta o celular
- Imprimir comprobante de recepción para el cliente
- Asignar mecánico o técnico responsable
- Asignar bahía de trabajo en tiempo real
- Cambiar estatus de la orden: recepción, diagnóstico, cotizado, en proceso, esperando refacción, concluido, listo para entrega, entregado
- Registrar técnicos asignados, insumos consumidos, actividades realizadas y tiempos de entrega
- Llevar bitácora completa por orden: fecha, hora, técnico responsable y acciones ejecutadas
- Controlar tiempos de respuesta por mecánico o técnico
- Cargar refacciones e insumos a la orden; quedan reservados o descargados del stock
- Cargar mano de obra por servicio del catálogo de servicios, con precio de catálogo como valor por defecto
- Cargar mano de obra libre con precio al momento: descripción, cantidad, mecánico responsable, tiempo estimado y precio definido al momento
- Si el precio manual de mano de obra queda por debajo del precio de catálogo o del precio mínimo del servicio, pedir autorización registrada con motivo y autorizador
- Registrar en cada línea de mano de obra: servicio, cantidad, mecánico responsable, tiempo, precio aplicado y autorizador cuando aplique
- Agregar tantas líneas de mano de obra como servicios se hayan realizado en la visita; sin máximo definido
- Si el mismo servicio se realiza dos veces, cargarlo como dos líneas separadas, cada una con su mecánico, tiempo y garantía
- Liquidar comisiones a mecánicos según la mano de obra operada
- Consultar estadísticas: servicios más solicitados y rentabilidad por taller
- Catálogo de servicios de muelles: cambio de hoja, refuerzo, arqueo, cambio de bujes y abrazaderas, con precio de mano de obra y tiempo estimado
- Cerrar la orden: cobro, facturación y guardado en el historial técnico

### 5.2 M-20 Expediente por Unidad e Historial

- Buscar expediente por placa, VIN, número de serie, cliente o folio de servicio
- Consultar historial completo de servicios preventivos y correctivos por unidad
- Consultar refacciones sustituidas, fechas y costos registrados
- Consultar insumos, mano de obra y servicios cobrados por orden
- Registrar observaciones técnicas del personal operativo
- Consultar historial acumulado: afinaciones, frenos, suspensión y reparaciones mayores
- Controlar garantías otorgadas sobre reparaciones realizadas
- Consultar garantías activas en refacciones y mano de obra
- Alertar el próximo servicio preventivo del cliente
- Anticipar servicios preventivos y recomendar mantenimientos futuros
- Consolidar expediente para flotillas corporativas
- Guardar la orden cerrada en el historial técnico de la unidad

### 5.3 M-21 Diagnóstico, Evidencia y WhatsApp (taller)

- Capturar fotografías desde la bahía durante la reparación
- Fotografiar rayones, golpes, abolladuras y piezas desgastadas
- Fotografiar refacciones usadas frente a repuestos nuevos instalados
- Adjuntar fotos de la falla, del estado inicial de recepción y del trabajo terminado al expediente
- Generar diagnóstico con fotos por hallazgo
- Generar presupuesto desglosado: trabajos, refacciones, mano de obra y costos
- Enviar diagnóstico, fotos del desgaste y cotización por WhatsApp
- Enviar liga con galería de imágenes que demuestran la falla
- Enviar reporte en PDF por WhatsApp con desglose de trabajos, costos y galería fotográfica
- Enviar estatus por WhatsApp: recepción, diagnóstico, entrega, con fotos del progreso
- Enviar mensajes automáticos y manuales con imágenes adjuntas
- Permitir aprobación remota de presupuestos por el cliente
- Permitir aprobación remota de presupuestos complementarios
- Guardar todas las imágenes e interacciones en la bitácora de la orden
- Notificar «vehículo listo para entrega» por WhatsApp
- Enviar ticket o factura electrónica PDF directamente al chat de WhatsApp

## 6. Módulos nuevos SIRE ERP seleccionados el 2026-11-25 (M-22 a M-25)

Se incluyen los puntos 2, 4, 5 y 6 de la comparación con SIRE ERP. Los puntos 1 (venta a bordo / reparto)  quedan fuera de esta versión; ver sección 8.
Se incluye nómina y recursos humanos. 

### 6.1 M-22 Contabilidad general con pólizas automáticas (punto 2)

- Consolidar cada venta, cobro, compra a proveedores e inventario de refacciones en la contabilidad general, sin procesos manuales
- Generar pólizas contables automáticas por ventas y compras
- Controlar cuentas por pagar a fabricantes y distribuidores mayoristas
- Consultar balanza de comprobación, libro mayor, estados financieros y diarios
- Vincular pólizas con CFDI, facturas, notas de crédito y complementos de pago
- Generar estados financieros y reportes contables por periodo, sucursal y centro de costos
- Mantener trazabilidad y auditoría de pólizas para fiscalistas

### 6.2 M-23 Tienda en línea / E-commerce propio (punto 4)

- Publicar catálogo de partes comerciales en tienda en línea propia
- Sincronizar inventarios, precios y pedidos en tiempo real entre POS, tienda y marketplaces
- Conectar con WooCommerce
- Sincronizar existencia y precios automáticamente; pausar la publicación cuando el POS vende la última pieza
- Bajar pedidos pagados como ventas del POS, con origen tienda en línea
- Cotizar envíos con paquetería para venta en línea
- Gestionar listados, preguntas y ventas en un solo lugar
- Surtir toda orden solo desde el POS

### 6.3 M-24 App móvil operativa (punto 5)

- Hacer auditorías de inventario a puerta abierta desde el celular
- Recibir proveedores desde el celular
- Dar altas de stock desde el celular
- Hacer toma física desde el celular
- Abrir órdenes de servicio en la puerta del taller, en tableta o smartphone
- Registrar datos del cliente, nivel de gasolina, kilometraje y firma digital en la recepción móvil
- Tomar fotos de golpes o rayones en la recepción móvil
- Consultar ventas, reportes e inventario en tiempo real desde el celular
- Consultar existencias al instante por sucursal y bodega
- Funcionar en Android e iOS
- Incluir las actividades del Taller y Órdenes de Servicio

### 6.4 M-25 Asistente gerencial por WhatsApp — SIREBot (punto 6)

- Consultar el negocio por WhatsApp, en lenguaje natural, para el dueño o gerente
- Consultar ventas del día y por periodo
- Consultar inventarios y existencias bajas
- Consultar cartera y cuentas por cobrar
- Consultar precios de partes
- Consultar márgenes y reportes clave
- No confundir con M-13: M-13 atiende al cliente final; M-25 consulta el negocio para el dueño o gerente
- No confundir con M-21: M-21 notifica al cliente de su orden; M-25 responde consultas internas del negocio

## 7. Portal Administrativo Central y Sincronización (M-26)

Portal en línea por fases: Laravel + MariaDB en hosting compartido para administración central; servidor central futuro opcional en VPS con ASP.NET Core + MariaDB para sincronización y consolidación. No es requisito para vender localmente. No vende en línea; la venta en línea es M-23.

### 7.1 Alta y puesta en marcha de una sucursal

- Dar de alta la empresa, con datos fiscales y comerciales
- Dar de alta la sucursal: identificador único, dirección, teléfonos, horarios y responsable
- Asociar a esa sucursal sus almacenes, su servidor local, sus cajas y sus usuarios
- Dar de alta el servidor local y registrar su versión
- Dar de alta cada caja o dispositivo, con identificador único, nombre, versión de aplicación, sistema operativo y periféricos
- Asignar credenciales de dispositivo, protegidas y revocables
- Sincronización inicial al configurar el inicio de una sucursal: descargar catálogo, listas de precios, parámetros, usuarios y permisos autorizados para esa sucursal, y verificar que quedó completa antes de vender

### 7.2 Administración de empresa, sucursales y usuarios

- Activar, suspender y dar de baja sucursales
- Crear, editar, bloquear y desactivar usuarios
- Asignar roles globales o por sucursal: administrador, dueño, gerente, encargado de compras, responsable de almacén, cajero, contador, auditor
- Definir permisos por módulo y acción, incluyendo autorizaciones para descuentos, cancelaciones, devoluciones y ajustes
- Asignar usuarios a sucursales y cajas
- Administrar políticas de contraseña y autenticación
- Consultar historial de accesos y sesiones
- Distribuir cambios de permisos a las sucursales; si una sucursal está desconectada, el cambio no se aplica hasta que se vuelva a comunicar, y mientras tanto sigue con la última configuración válida

### 7.3 Administración de dispositivos

- Activar, bloquear, revocar o dar de baja cajas y dispositivos
- Consultar última actividad y última comunicación por caja y por sucursal
- Registrar activación y baja de dispositivos en auditoría
- Revocar credenciales de un dispositivo perdido o dado de baja, sin afectar a los demás
- Ver sección 13 para el modelo de datos de dispositivos, enrolamiento y modo emergencia

### 7.4 Parámetros globales y por sucursal

- Definir parámetros globales: moneda, zona horaria y formatos
- Definir impuestos y parámetros fiscales
- Definir tipos de pago habilitados
- Definir políticas de descuentos y autorizaciones
- Definir reglas de devolución y cancelación
- Definir parámetros de inventario mínimo y máximo
- Definir políticas de venta con stock insuficiente
- Definir configuración de tickets y datos comerciales
- Definir parámetros de sincronización
- Definir excepciones por sucursal sobre los parámetros globales, solo donde aplique

### 7.5 Configuración versionada, publicada y auditada

- Versionar cada cambio de configuración, con actor, fecha, entidad y valores modificados
- Publicar una versión solo cuando esté completa y autorizada
- Auditar quién cambió qué, cuándo y qué versión quedó activa en cada sucursal
- No aplicar una versión parcial: una sucursal queda en la última versión válida hasta que descarga la nueva completa

### 7.6 Habilitación de módulos por fases

- Activar capacidades de forma gradual, por empresa o por sucursal: sincronización central, compras centralizadas, inventario consolidado, transferencias entre sucursales, facturación electrónica, portal de consulta de inventario, WhatsApp y analítica avanzada
- No activar una función si sus dependencias todavía no están instaladas o configuradas

### 7.7 Monitoreo real

- Consultar última conexión por sucursal y caja, versión de aplicación y versión de configuración
- Consultar operaciones pendientes, errores y reintentos
- Identificar conflictos que requieren intervención
- Consultar confirmaciones de recepción del centro
- Reintentar envíos de forma segura, sin duplicar
- Distinguir tres estados, sin mezclarlos: sucursal desconectada, sincronización atrasada y error de procesamiento
- Mostrar siempre la antigüedad y frescura de los datos: fecha y hora de la última sincronización por sucursal
- Alertar errores repetitivos y estado de respaldos reportado por los agentes locales

### 7.8 Cómo sincroniza

- Cada operación nace en la sucursal con identificador global único, con empresa, sucursal, servidor, terminal, fecha y hora local y versión del esquema
- Guardar la operación y su evento de salida en la misma transacción local, patrón Outbox/Inbox
- Al volver internet, la sucursal envía lo pendiente y descarga lo autorizado por el centro
- Registrar lo recibido en el centro con control de duplicados y confirmar recepción
- No duplicar ventas ni movimientos en los reintentos
- Enviar los errores permanentes a una cola de revisión, sin perderlos ni reintentarlo en infinito
- Regla de autoridad: catálogo y parámetros globales, autoridad central cuando esa administración está habilitada; ventas e inventario nacen en la sucursal y se consolidan en el centro; el inventario se deriva de movimientos, no se sobrescriben cantidades; los precios llevan versión, vigencia y política de autoridad; no usar replicación bidireccional directa de tablas como mecanismo principal

### 7.9 Consolidación y consultas gerenciales

- Consolidar ventas e inventario de toda la cadena en el servidor central
- Centralizar compras y transferencias cuando esa fase esté habilitada
- Generar reportes consolidados por sucursal, periodo, cliente, vendedor y producto
- Consultar existencias consolidadas con su antigüedad visible por sucursal
- Consultar ventas, existencias bajas, cartera y precios por WhatsApp con el asistente gerencial, M-25; ese asistente consulta los datos consolidados, no la base local de una caja

## 8. Enriquecimientos ya incorporados en módulos existentes (v2.0)

- M-03: historial de precios de compra por proveedor y margen sugerido por proveedor
- M-08: cotización desde un diagnóstico de taller, con fotos y desglose de trabajos
- M-10: cobro de una orden de servicio cerrada sin recapturar líneas; porcentaje de descuento del cliente aplicado en automático; descuentos no acumulables, solo 1 por línea y se aplica el mayor porcentaje
- M-11: reorden automático por stock mínimo y máximo; pronóstico de inventario por demanda; reserva o descarga de refacciones al agregarlas a una orden de servicio
- M-12: ticket con código QR para autofacturación; complementos de pago; facturación de orden de servicio con un clic
- M-15: expediente consolidado por flotilla; mantenimiento preventivo programado por unidad
- M-17: tableros de BI de márgenes por marca y línea; reportes por área con exportación a Excel y PDF; catálogo de servicios de taller con precio mínimo de mano de obra por servicio
- M-19: mano de obra libre con precio al momento, con autorización registrada si queda por debajo del precio de catálogo o del precio mínimo; tantas líneas de mano de obra como servicios realizados, sin máximo definido
- M-18: líneas de crédito a talleres y flotillas con límite, saldo y bloqueo automático por vencimiento; expediente y garantías activas del cliente; porcentaje de descuento por cliente para ventas en POS, con vigencia y tope máximo
- Modelo de datos multi-empresa y multi-sucursal: EmpresaId y SucursalId en todas las tablas de operación, desde el día 1 (ver sección 12)
- Control de terminales autorizadas: tabla Dispositivos con enrolamiento por código, token por terminal y modo emergencia (ver sección 13)
- Orden de desarrollo por prioridad en 7 olas (P0–P6) para arrancar operaciones, con la ruta crítica P0–P2 (ver sección 14)

## 9. Incluir 

- Nómina y recursos humanos (punto 3 de la comparación SIRE): listas de raya, acumulados, dispersión e incidencias 
- Incorpora la biblioteca de reportes por área de M-17

## 10. Lo mínimo que debe contener la primera versión (sin cambios)

- [ ] M-02 Catálogo OEM de aplicaciones, importado y versionado
- [ ] M-03 Catálogo local con parte comercial, SKU y referencias cruzadas
- [ ] M-04 Buscador por número normalizado, VIN básico, placa y texto con sinónimos
- [ ] M-05 Navegación vehicular en 8 pasos, con motor obligatorio
- [ ] M-06 Ficha interna de parte con compatibilidad y cruzadas
- [ ] M-10 POS de mostrador con cobro mixto, descuento autorizado, devolución y corte por usuario
- [ ] M-11 Inventario append-only con saldo por bodega, ubicaciones, alertas y toma física autorizada
- [ ] M-12 CFDI 4.0: factura individual, factura global, nota de crédito y cancelación
- [ ] M-17 Administración de empresa, sucursales, bodegas, precios y parámetros fiscales
- [ ] M-18 Clientes, usuarios, roles, permisos y bitácora

Fuera de la primera versión: portal público, disponibilidad en red, cotización por WhatsApp, operación offline, partes usadas, flotillas, contabilidad, agente de IA, taller y órdenes de servicio, expediente por unidad, diagnóstico y WhatsApp de taller, contabilidad general con pólizas, tienda en línea, app móvil, asistente gerencial por WhatsApp y portal administrativo central y sincronización, nomina y recursos humanos

## 11. Orden sugerido después del MVP

Ver sección 14 para el orden completo por prioridad (olas P0–P6); el orden de esta sección se mantiene y es consistente con las olas P4–P6.

- Fase 2 taller: M-19, M-20, M-21, usados e IA, si el taller es central para el cliente
- Después: M-22 Contabilidad general, M-23 Tienda en línea, M-24 App móvil, M-25 Asistente gerencial por WhatsApp, M-26 Portal Administrativo Central y Sincronización, nomina y recursos humanos
- Después: M-01, M-07, M-08, M-09, M-13, M-14, M-15, M-16, en el orden que defina el cliente

## 14. Orden de desarrollo por prioridad para arrancar operaciones

Ordenado por dependencia: cada ola necesita la anterior terminada para probarse; no es por valor aislado. Las olas P0–P2 son el MVP (10 módulos) y lo que se necesita para abrir la sucursal.

### 14.1 Ola P0 — Fundación (antes de construir lo demás)

- M-17 Panel administrativo y catálogos maestros: empresa, sucursales, bodegas, cajas, precios y parámetros
- M-18 Clientes, cuentas y permisos: clientes, usuarios, roles, permisos y bitácora
- Modelo de datos multi-empresa y multi-sucursal (sección 12): EmpresaId y SucursalId desde el día 1
- Control de terminales autorizadas (sección 13): tabla Dispositivos y enrolamiento
- Fundación previa (3.11): empresa, sucursal, bodega y caja creadas, usuarios activos, índices de búsqueda
- Sin esta ola no se puede construir ni probar ningún otro módulo

### 14.2 Ola P1 — Catálogo (encontrar la parte correcta)

- M-03 Catálogo local / aftermarket: parte comercial con SKU, marca, costo y referencias
- M-02 Catálogo OEM de aplicaciones: importación versionada por paquetes
- M-06 Ficha de parte y compatibilidad: aplicaciones vehiculares y referencias cruzadas
- M-04 Buscador inteligente: número normalizado, VIN, placa, texto y código de barras
- M-05 Navegación vehicular guiada: marca, modelo, año, motor, categoría, grupo, tipo y partes
- El catálogo es el corazón del negocio: sin partes dadas de alta no hay venta ni inventario que controlar

### 14.3 Ola P2 — Vender y cobrar (apertura de la sucursal)

- M-11 Inventario y almacenes: movimientos append-only, saldo por bodega, ubicaciones, alertas y toma física
- M-10 Punto de venta (POS): mostrador con cobro mixto, descuento autorizado, devolución y corte por usuario
- M-12 Facturación CFDI 4.0: factura individual, factura global, nota de crédito y cancelación
- Con las olas P0–P2 la sucursal abre: catálogo + POS + inventario + CFDI en 1 sucursal
- Orden interno: inventario antes que POS, porque el POS valida existencia antes de cobrar; CFDI al final, porque factura sobre la venta

### 14.4 Ola P3 — Operación diaria sin fricción

- M-08 Cotización asistida (WhatsApp): cotizar y convertir en venta sin recapturar
- M-16 Offline-first y hardware local: folio provisional reconciliable, PWA y modo kiosko
- M-07 Disponibilidad en red: existencia por sucursal y traspaso; cobra valor al abrir la 2ª sucursal

### 14.5 Ola P4 — Taller (Fase 2 taller)

- M-19 Taller y Órdenes de Servicio
- M-20 Expediente por Unidad e Historial
- M-21 Diagnóstico, Evidencia y WhatsApp (taller)
- Fase 2 con prioridad sobre usados e IA, si el taller es central para el cliente

### 14.6 Ola P5 — Gestión y crecimiento

- M-22 Contabilidad general con pólizas automáticas
- M-26 Portal Administrativo Central y Sincronización
- M-24 App móvil operativa
- M-25 Asistente gerencial por WhatsApp (SIREBot)
- M-23 Tienda en línea / E-commerce propio

### 14.7 Ola P6 — Canales y resto

- M-01 Portal público y oferta comercial
- M-09 Partes usadas y reconstruidas
- M-13 Agente de IA en WhatsApp
- M-15 Multi-sucursal, flotillas y contabilidad (lo que no cubren M-22 y M-26: flotillas y envíos)
- Nomina y recursos humanos

### 14.8 Ruta crítica para abrir lo antes posible

- Lo mínimo para abrir: olas P0, P1 y P2, en ese orden
- Lo que más retrasa la apertura si se deja para después: el catálogo (P1), porque cargar y vincular partes toma más tiempo que programar el POS
- Lo que se puede hacer en paralelo al desarrollo: captura del catálogo con las plantillas (productos, aplicaciones, referencias), alta de clientes y proveedores, y carga del inventario inicial
- Lo que no bloquea la apertura y va después: taller, contabilidad, portal central, app móvil, tienda en línea y canales

## 12. Modelo de datos multi-empresa y multi-sucursal

Concebir la base así desde el día 1

### 12.1 Jerarquía

- Empresa → Sucursal → todo lo demás
- Empresa: el cliente que compra el sistema; Juquilita es la Empresa 1; cada refaccionaria cliente nueva es otra empresa, con sus propios datos, usuarios y catálogo
- Sucursal: cada tienda de la empresa; Juquilita hoy tiene 1, mañana puede tener 2 o 3

### 12.2 EmpresaId y SucursalId en las tablas

- Llevar EmpresaId y SucursalId en todas las tablas de operación: ventas, detalle de venta, movimientos de inventario, inventario por almacén, compras, traspasos, cortes de caja, órdenes de servicio, clientes, proveedores, usuarios, folios y CFDI
- Llevar EmpresaId y SucursalId en las tablas maestras por empresa o sucursal: listas de precios, parámetros, series de folios, cajas, dispositivos y almacenes
- Regla de oro: ninguna consulta de operación sin filtro por EmpresaId y SucursalId; eso es lo que aísla a una empresa de otra y a una sucursal de otra
- El token de acceso del usuario lleva EmpresaId y SucursalId; el API toma la sucursal del token, no de lo que manda el front
- Cada operación nace con identificador global único (GUID), con empresa, sucursal, servidor, terminal, fecha y hora local y versión del esquema

### 12.3 Qué es global, por empresa y por sucursal

- Global, compartido: catálogo OEM / TecDoc, marcas, modelos y años
- Por empresa: catálogo comercial, precios, clientes, proveedores y razón social para CFDI
- Por sucursal: stock, ventas, cajas, parámetros y folios
- Folios consecutivos por sucursal y serie, sin colisiones entre sucursales

### 12.4 Base local y base central: el mismo esquema

- En el servidor local de la sucursal, la base tiene la misma estructura, con su EmpresaId y SucursalId fijos
- En el VPS, una sola base central MariaDB con todas las empresas y sucursales juntas, con el mismo esquema y el detalle transaccional completo, no solo resúmenes
- La misma base central hace tres trabajos: destino de sincronización, base del portal de administración central (M-26) y base de operación en modo emergencia; no son bases distintas
- En modo emergencia, el API de la sucursal escribe directo en la base central, en las mismas tablas; al volver el servidor local, solo se trae de regreso lo creado durante la emergencia
- Sincronización frecuente de local al VPS para que el respaldo en central esté fresco; mientras más fresco, menos datos faltan al cambiar a emergencia

## 13. Control de terminales autorizadas (Dispositivos)

Separar dos cosas: quién entra y desde qué equipo entra; un usuario válido desde una terminal no autorizada no puede vender.

### 13.1 Tabla Dispositivos

- DispositivoId, EmpresaId, SucursalId, Nombre, Tipo, Estado, TokenHash, PermiteEmergencia, UltimaConexion
- La tabla vive en la base central y se replica a cada sucursal por sincronización
- Cada terminal tiene su propio registro; no hay usuario genérico de caja compartido
- Registrar en cada venta, movimiento y corte: UsuarioId y DispositivoId

### 13.2 Alta de una terminal nueva (enrolamiento)

- El administrador crea el dispositivo en el portal central: empresa, sucursal, nombre y tipo
- El portal genera un código de enrolamiento de un solo uso, de 8 dígitos, que expira en 15 minutos, o un QR
- En la terminal se abre el front de Angular por primera vez y se captura ese código
- El API valida el código, genera un token de dispositivo único, lo guarda hasheado en la base y cifrado en la terminal
- Cada petición lleva el JWT del usuario y el token del dispositivo en un header; sin token de dispositivo, el API responde 403

### 13.3 Validación en cada petición

- El dispositivo existe y está Activo, no Bloqueado ni Pendiente
- El dispositivo pertenece a esa EmpresaId y SucursalId
- El usuario también pertenece a esa empresa y sucursal
- El tipo de terminal tiene permiso para ese módulo; una tableta de bodega no abre el POS

### 13.4 Operación sin internet

- La lista de dispositivos autorizados baja del portal central a la sucursal por sincronización, igual que el catálogo
- La terminal vende sin internet porque el API local valida contra su MariaDB local
- Al revocar una terminal en el portal, la revocación viaja en la siguiente sincronización y el servidor local la bloquea

### 13.5 Modo emergencia en el VPS

- PermiteEmergencia = 1 solo para las terminales que decida el administrador
- Al caer la sucursal, se marca la sucursal en ModoEmergencia = 1 en el portal
- Las terminales apuntan a la URL del VPS en vez de a la IP local; el API del VPS valida el mismo token contra la misma base central
- Cada petición lleva EmpresaId y SucursalId, así cada terminal solo ve los datos de su sucursal
- Al volver el servidor local, se apaga el modo emergencia y las terminales regresan a la IP local; los datos escritos en el VPS ya están en la base central


### 13.6 Robo o pérdida de una terminal

- Poner la terminal en Bloqueado en el portal; en el VPS el bloqueo es inmediato, en local al sincronizar
- Revocar al usuario si es necesario
- No apoyarse solo en filtrar por MAC o por IP; el control real es token de dispositivo + usuario + sucursal, y que solo el portal central pueda dar de alta o de baja
