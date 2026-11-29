---
name: catalogo-partes
description: Catálogo de partes del Sistema Integral para Refaccionarias (M-02 a M-06). Usar cuando se programe o revise catálogo OEM, catálogo local/aftermarket, buscador, navegación vehicular o ficha de parte. Contiene compatibilidad solo por tabla de aplicaciones, normalización de números, referencias cruzadas, VIN/placa y la importación versionada sin duplicados. El catálogo es lo que más puede retrasar la apertura (v2.2 §14.8).
---

# Catálogo de partes — M-02 a M-06

Fuente: funcionalidad mínima v2.2 §3.1–§3.5 y §14, especificación `02-reglas-transversales.md` §11 y `06-integraciones.md` §5, modelo `01-modelo-datos.md` §4.
El catálogo es el corazón del negocio: sin partes dadas de alta no hay venta ni inventario que controlar. Es también el riesgo de calendario mayor: resolver la fuente del catálogo en Fase 0.

## 1. Dos catálogos distintos, no mezclarlos

- **Parte OEM (M-02):** identifica y cruza. Tiene número OEM, tipo de parte, marca de vehículo, posición/lado, estado (activa, descontinuada, sustituida) y `version_catalogo`. No se vende directamente.
- **Parte Comercial (M-03):** se vende. Tiene SKU interno único por empresa, código de barras, nombre comercial, marca de parte (fabricante aftermarket/OEM), tipo de parte, unidad, costo de referencia, activa/inactiva y estado.
- Una parte comercial puede responder a varios números OEM; un número OEM puede tener varias opciones comerciales (original, OEM y genérica).
- No inventar precios, existencias ni compatibilidades. El precio nace en lista de precios o cotización; la existencia nace en movimientos de inventario; la compatibilidad nace en la tabla de aplicaciones.

## 2. Compatibilidad — la regla más importante

- RN-01: compatibilidad SOLO por tabla de aplicaciones marca-modelo-año-motor (`Compatibilidad` entre `VehiculoConfig` y `ParteOEM`). Nunca por similitud de nombre ni por descripción.
- Cada registro de compatibilidad guarda: `vehiculo_config_id`, `parte_oem_id`, posición, lado, `nota_aplicacion`, `fuente` y `version_catalogo`. Único por (vehículo, parte, posición, lado).
- Parte sin aplicación confirmada para el vehículo en contexto: mostrar con advertencia «verificar», no como compatible; derivar a cotización, nunca precio cerrado.
- Parte descontinuada: mostrar su sustituto vigente si existe cruzada vigente.
- La compatibilidad no debe inferirse únicamente por descripción; el sistema conserva la fuente y permite revisión humana.
- Fuente inicial del catálogo y de compatibilidad — Por definir (licencia tipo TecDoc o mapeos propios para el parque vehicular mexicano). No inventar la fuente.

## 3. Navegación vehicular guiada (M-05) — 8 pasos en orden

1. Marca — 2. Modelo — 3. Año — 4. Motor — 5. Categoría — 6. Grupo — 7. Tipo de parte — 8. Partes.
- Cada nivel filtra el siguiente; no se ofrece un motor que no exista para ese modelo y año.
- RN-02: el paso Motor es obligatorio antes de listar partes dependientes de versión. No rellenar con partes de otro motor.
- Combinación sin partes: estado vacío con opción de cambiar el motor o buscar por número de parte; nunca rellenar con partes de otro motor.
- Mostrar migas de pan y retroceder un nivel sin perder los anteriores.
- Seleccionar región: MX/USA/CA, Europa, Asia, Todas. Reiniciar modelo y año al cambiar de región.
- `VehiculoConfig` es la unidad de aplicación: modelo + motor + año desde/hasta + transmisión + versión. Único por esa combinación.

## 4. Buscador inteligente (M-04)

- RN-03: números de parte se comparan normalizados: mayúsculas, sin guiones, espacios ni ceros decorativos definidos por marca. `DDNC-9911`, `ddnc 9911` y `DDNC9911` son la misma búsqueda. Guardar `numero_oem_normalizado` y buscar por él, con índice.
- Buscar por: número de parte normalizado, VIN de 17 caracteres sin I, O ni Q, placa mexicana, texto libre (nombre, categoría, sinónimos del giro: balata, rótula, mangueta) y código de barras en mostrador, directo al SKU comercial.
- Mostrar sugerencias al escribir. Desambiguar coincidencias múltiples por marca de parte.
- Priorizar partes aplicables al vehículo en contexto.
- VIN parcial o inválido: tratarlo como texto y avisar. Placa sin registro previo: no inventar el vehículo; pedir marca/modelo/año.
- Proveedor de decodificación VIN/placa — Por definir. Sin decodificador, la búsqueda por VIN/placa queda como texto y la navegación manual sigue funcionando.
- En cero resultados: quitar filtro de motor, buscar referencia cruzada o derivar a cotización. Nunca página muerta.
- Sinónimos controlados en `SinonimoBusqueda` (término común → tipo de parte / parte). Los sinónimos no crean partes duplicadas.

## 5. Referencias cruzadas (M-03 / M-06)

- RN-04: toda referencia cruzada es bidireccional para búsqueda, pero la sustitución puede ser direccional (A sustituye a B sin que B sustituya a A).
- `ReferenciaCruzada`: origen (oem/comercial), destino (oem/comercial), `numero_alterno` normalizado con índice, `tipo_relacion` (equivalente, sustituto, superada_por), `direccion` (bidireccional, origen_a_destino), `fuente` y `version_catalogo`.
- Registrar números alternos de la parte. Vincular una parte comercial a uno o varios números OEM.
- Ofrecer varias opciones comerciales para un mismo OEM: original, OEM y genérica.
- Ficha de parte (M-06): mostrar nombre y número OEM/SKU, categoría, grupo y tipo, aplicaciones vehiculares confirmadas por tabla, alternativas y cruzadas, posición y lado (delantera/trasera, izquierda/derecha), sustituto vigente si está descontinuada, bloque de disponibilidad, y derivar a cotización cuando no hay existencia.
- «DER/IZQ» en el nombre indica uso en ambos lados y no duplica la ficha.
- Marcar como «verificar» la parte sin aplicación confirmada para el vehículo en contexto.

## 6. Catálogo local: alta y precios (M-03)

- Alta/edición de parte comercial: SKU único por empresa, código de barras, nombre comercial, marca de parte, tipo de parte, unidad, costo de referencia.
- Activar y desactivar partes comerciales (no borrarlas: las ventas históricas guardan snapshot).
- Registrar historial de precios de compra por proveedor (`ProveedorProducto`: código de proveedor, costo, vigencia) y sugerir margen por proveedor.
- Precios por tipo de cliente (mostrador, taller, flotilla, mayoreo) en `ListaPrecio`/`Precio`, con versión y vigencia. Cambios de precio solo a ventas nuevas (RN-25).
- Catálogo inicial de Juquilita (muelles, 2026-11-26): 389 productos (KATAI 348 + ENSA 41), 386 aplicaciones, 450 referencias cruzadas, sin precios (los catálogos no los traen). Verificar los datos de ENSA contra el catálogo impreso. Los precios, costos y existencia inicial los llena Juquilita en las plantillas de captura.

## 7. Importación versionada — sin duplicados

- RN-24: importar el catálogo por paquetes versionados; reimportar sin duplicar; una versión parcial nunca queda activa.
- Cada registro guarda su `version_catalogo` de origen. El catálogo maestro es inmutable por versión: vehículos, partes OEM, aplicaciones y cruzadas llegan por versión.
- Importar el mismo paquete 2 veces no duplica nada (idempotente por versión).
- Actualizar el catálogo por paquetes versionados en horas de baja operación.
- Índices obligatorios desde el día 1: número normalizado en `ParteOEM`, `ParteComercial` y `ReferenciaCruzada.numero_alterno`; compatibilidad por `vehiculo_config_id` y por `parte_oem_id` (ambas direcciones); texto completo sobre nombre + sinónimos, con el vehículo en contexto como filtro, no como texto.

## 8. Checklist para el revisor (M-02–M-06)

Verificar pasa/falla:
1. ¿La compatibilidad se consulta solo por tabla de aplicaciones, nunca por nombre?
2. ¿El motor es obligatorio antes de listar partes dependientes de versión?
3. ¿Los números se comparan normalizados y con índice?
4. ¿La cruzada es bidireccional en búsqueda y la sustitución direccional donde aplica?
5. ¿La parte sin aplicación confirmada se marca «verificar» y deriva a cotización, sin precio cerrado?
6. ¿Reimportar el mismo paquete no duplica nada y una versión parcial no queda activa?
7. ¿La ficha distingue posición y lado, y muestra sustituto vigente si está descontinuada?
8. ¿No se inventaron precios, existencias ni compatibilidades?

Si algo falla, devolver la lista exacta de fallos. El revisor no corrige código.
