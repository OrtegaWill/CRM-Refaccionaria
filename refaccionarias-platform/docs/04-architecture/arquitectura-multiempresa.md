# Arquitectura multiempresa y multisucursal

Fase 3 — 2026-11-29 — Estado: PROPUESTO (DEC-040, DEC-052)

## 1. Tres niveles

```mermaid
flowchart TD
    O[Organización: quien licencia la plataforma] --> E1[Empresa: razón social A]
    O --> E2[Empresa: razón social B]
    E1 --> S1[Sucursal 1]
    E1 --> S2[Sucursal 2]
    E2 --> S3[Sucursal 3]
    S1 --> A1[Almacenes]
    S1 --> C1[Cajas]
    S1 --> T1[Terminales]
```

Las fuentes usaban "empresa" para dos cosas: el cliente que contrata el sistema y la razón social que factura (DP-07). Se separan. El cliente de validación es una organización con una empresa y una sucursal; el modelo no cambia cuando crezca.

## 2. A qué nivel vive cada dato

| Nivel | Datos | Fuente |
|---|---|---|
| Plataforma (compartido por todas las organizaciones) | Catálogo automotriz de referencia: taxonomía vehicular, partes de referencia, aplicaciones publicadas; catálogos fiscales oficiales | DEC-029 |
| Organización | Usuarios, licencia, módulos contratados | DEC-052 |
| Empresa | Terceros, condiciones comerciales, crédito, catálogo comercial, listas de precios, reglas de descuento, roles, emisor fiscal, parámetros de empresa | DEC-029, DEC-052 |
| Sucursal | Almacenes, existencias, movimientos, cajas, turnos, documentos de venta y compra, órdenes de servicio, series de folios, terminales, parámetros de sucursal | DEC-029 |

Consecuencia: un cliente es el mismo en todas las sucursales de la empresa y su crédito es uno (BR-FIN-001); una venta pertenece a una sucursal.

Punto por validar: las fuentes dicen que el catálogo automotriz es global, pero el cliente de validación aporta su propio catálogo (DEC-049). Se resuelve con dos capas: referencia de plataforma (puede estar vacía) y aplicaciones propias de la empresa. Las aplicaciones propias no se comparten con otras organizaciones.

## 3. Aislamiento

| Mecanismo | Dónde |
|---|---|
| Columnas `organizacion_id`, `empresa_id` y `sucursal_id` según el nivel del dato | Todas las tablas de negocio |
| Filtro automático por contexto en todo acceso a datos; no se puede omitir desde un caso de uso | Capa de infraestructura de cada módulo |
| Empresa y sucursal tomadas de la sesión, nunca de la petición | Canal de peticiones |
| Pruebas automáticas de aislamiento por cada recurso de la API | `09-testing/pruebas-seguridad.md` |
| Llaves únicas que incluyen la empresa o la sucursal (código de producto por empresa, folio por sucursal y serie) | Modelo físico |

En el servidor de una sucursal normalmente hay datos de una sola empresa y una sola sucursal, pero el filtro existe igual: el mismo código corre en el nivel central, donde conviven varias.

## 4. Datos de empresa en un servidor de sucursal

Terceros, catálogo y precios son de la empresa, pero cada sucursal tiene su copia local para operar sin internet.

| Etapa | Quién es dueño del dato de empresa | Cómo llega a la sucursal |
|---|---|---|
| E1 y E2: una sucursal | La propia sucursal | Se captura ahí |
| V1: varias sucursales | El nivel central | Distribución por versión (catálogo, precios, configuración) y por evento (terceros) |

Casos que V1 debe resolver y que se dejan diseñados en `arquitectura-sincronizacion.md`:

- **Cliente creado en mostrador sin conexión**: la sucursal lo crea con identificador global; al sincronizar, el central lo acepta o detecta un posible duplicado para fusión.
- **Crédito compartido**: el saldo consolidado vive en el central. Sin conexión, la sucursal valida contra el último saldo conocido y un margen configurable; el riesgo de exceder el límite es aceptado y queda visible. Esta regla es PROPUESTA y requiere decisión del negocio.
- **Precio cambiado en el central**: aplica en la sucursal cuando recibe la versión; hasta entonces vende con el precio anterior, y la venta guarda el precio aplicado.

## 5. Usuarios y alcance

Un usuario pertenece a la organización y recibe roles con alcance (organización, empresa o sucursal). Al iniciar sesión en una terminal queda en la sucursal de esa terminal; solo entra si tiene alguna asignación que la cubra. En la consola central (V1) un usuario con alcance de empresa puede cambiar de sucursal para consultar.

## 6. Folios y documentos

Las series son por sucursal y tipo de documento, con prefijo que identifica a la sucursal, de modo que dos sucursales nunca emiten el mismo folio. Las series fiscales son por empresa y las administra FIS.

## 7. Qué no cambia cuando llega la segunda sucursal

Esquema, identificadores, columnas de aislamiento, eventos en la bandeja de salida. Por eso se incluyen desde E1 aunque entonces no se usen (recomendación 5 de la Fase 1).
