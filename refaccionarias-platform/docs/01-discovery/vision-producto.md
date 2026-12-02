# Visión del producto

Fase 1 — 2026-11-29 — Estado: PROPUESTO para aprobación. Se basa en la directriz D-15 (DEC-030) y en las fuentes D-01 y D-02.

## 1. Enunciado

Una **plataforma empresarial modular ERP + CRM** para pequeñas y medianas empresas comerciales y de servicios con una o varias sucursales, que opera de forma local en cada sucursal y puede consolidarse en un servicio central. Cada empresa habilita solo los módulos que necesita. Los giros se atienden con módulos especializados montados sobre un núcleo común.

El primer giro es la **refaccionaria con taller**, y su primera implementación es una refaccionaria de vehículo pesado.

## 2. Para quién

| Destinatario | Necesidad | Fuente |
|---|---|---|
| Dueño o director de una empresa comercial con sucursales | Controlar ventas, inventario, compras, crédito y caja de todas sus sucursales, y seguir vendiendo cuando falla internet | D-01 §1, §2 |
| Personal de mostrador de una refaccionaria | Encontrar la parte correcta para un vehículo y venderla rápido | D-02 §1 |
| Taller de servicio | Recibir, diagnosticar, presupuestar, reparar y entregar con evidencia e historial | D-02 §5, D-15 §H |
| Proveedor de la plataforma | Vender el mismo producto a otros negocios y a otros giros sin rehacerlo | D-15 §2; D-02 §4.1, §12.1 |

## 3. Las tres capas del producto

| Capa | Qué contiene | Regla |
|---|---|---|
| Núcleo empresarial | Organización, seguridad, auditoría, configuración, módulos, documentos, notificaciones, sincronización | No conoce productos, vehículos ni órdenes de servicio |
| Módulos generales | Terceros, catálogo, inventario, compras, ventas, POS, finanzas, CRM, reportes | Sirven a cualquier comercio o empresa de servicios |
| Localización y giro | Fiscal México (CFDI); extensión automotriz (compatibilidad, OEM, vehículos); taller | Se habilitan por empresa; contienen las reglas propias del país o del sector |

## 4. Propuesta de valor del primer escenario

Lo que distingue al producto frente a un punto de venta genérico, según las fuentes:

1. **Encontrar la parte correcta**: catálogo con compatibilidad por vehículo, referencias cruzadas y búsqueda por número normalizado [D-02 §3.1–3.5].
2. **Vender sin depender de internet**, con inventario confiable porque nunca se edita a mano [D-01 §3].
3. **Mostrador y taller en un solo sistema**: la refacción que se instala en el taller sale del mismo inventario, y el cliente tiene un solo historial [D-02 §5; D-15].
4. **Facturación mexicana integrada** [D-02 §3.8].
5. **Crecer de una a varias sucursales** sin cambiar de sistema [D-01 §2].

## 5. Principios del producto

Recuperados de las fuentes y confirmados por más de una:

1. Local-first: la sucursal opera con su propia API y base de datos.
2. La API es la única puerta a los datos.
3. Las operaciones confirmadas no se borran ni se editan; se compensan.
4. La existencia se deriva de movimientos.
5. Toda acción sensible exige permiso y deja registro.
6. La sincronización es opcional, idempotente y con propiedad del dato definida.
7. No se inventan precios, existencias, compatibilidades ni datos fiscales.

Agregados por D-15:

8. El núcleo no contiene reglas de ningún giro.
9. Desactivar un módulo no borra datos ni deja inconsistencias.
10. Clientes, productos, servicios y operaciones existen una sola vez.
11. Monolito modular; sin microservicios mientras no hagan falta.
12. Nada se programa sin especificación aprobada.

## 6. Lo que el producto no es (por ahora)

- No es un sistema contable completo. La contabilidad general y la nómina son módulos futuros [D-04; D-15 §I].
- No es una tienda en línea ni un marketplace. Son canales futuros que venden contra el mismo inventario [D-02 §6.2].
- No sustituye la validación fiscal con el PAC y el contador [D-01 §7.12].
- No promete continuidad ante la caída del servidor local hasta que exista y se pruebe una solución [D-01 §5.3].
- No copia software, interfaces ni datos de Nexus Autoparts o SIRE ERP; solo toma su cobertura funcional como referencia [D-01 §17].

## 7. Criterios de éxito

| Horizonte | Criterio | Fuente |
|---|---|---|
| Entrega 1 | Una sucursal vende, factura y cuadra inventario durante dos semanas usando solo el sistema | D-04 |
| Entrega 2 | Una orden de servicio recorre el flujo completo, de la recepción a la entrega, con consumo de inventario y cobro sin duplicados | D-15 §8 |
| Primera versión comercial | Una segunda empresa se da de alta habilitando módulos, sin cambios de código | D-15 §2 (PROPUESTO) |
| Evolución | Un segundo giro se atiende agregando un módulo, sin tocar el núcleo | D-15 §2 (PROPUESTO) |

## 8. Supuestos que deben confirmarse

- El cliente de validación es a la vez el primer cliente y el caso de validación de la plataforma (DP-01).
- El taller es parte del negocio actual del cliente y no solo una línea futura (DP-08).
- El proveedor de la plataforma pretende venderla a otras empresas (D-02 §4.1 lo sugiere; DP-27).
