# Propuesta inicial de modularización

Fase 1 — 2026-11-29 — Estado: PROPUESTO. No es la arquitectura definitiva; esa se diseña en la Fase 3. Su propósito aquí es mostrar que todas las funcionalidades existentes tienen destino y que las dependencias no forman ciclos.

## 1. Módulos propuestos

| Código | Módulo | Clase | Responsabilidad | Módulos de D-02 que absorbe |
|---|---|---|---|---|
| CORE | Núcleo empresarial | Transversal, siempre activo | Organización (empresa, sucursal, bodega como lugar, caja como punto), usuarios, roles, permisos, autorizaciones, auditoría, parámetros, series de folios, catálogos generales, archivos, notificaciones, registro de módulos, licencias | M-17 (parte administrativa), M-18 (usuarios y permisos) |
| SYN | Sincronización y dispositivos | Transversal | Dispositivos y enrolamiento, identificadores globales, outbox e inbox, monitoreo, consola central | M-16, M-26, D-02 §13 |
| TER | Terceros | General, base | Entidad común de clientes y proveedores: datos, contactos, direcciones, datos fiscales, clasificación, condiciones comerciales | M-18 (clientes), proveedores de M-11 |
| CAT | Catálogo comercial | General, base | Productos, servicios, marcas, categorías, unidades, códigos, atributos, listas de precios, impuestos por concepto | M-03, precios de M-17 |
| INV | Inventarios | General | Almacenes, ubicaciones, movimientos, saldos, reservas, traspasos, conteos, costos | M-11, M-07 |
| COM | Compras | General | Requisiciones, cotizaciones de proveedor, órdenes, recepciones, devoluciones, costos por proveedor, reabastecimiento | Compras de M-11; D-01 §7.3–7.4 |
| VEN | Ventas | General | Cotizaciones, pedidos, ventas, descuentos, devoluciones, cancelaciones, anticipos, documento comercial | M-10 (parte comercial), M-08 (cotización) |
| POS | Punto de venta y caja | General, depende de VEN | Turnos, cobro, tickets, movimientos de caja, cortes, periféricos | M-10 (caja) |
| FIN | Finanzas operativas | General | Cuentas por cobrar, crédito, cuentas por pagar, tesorería, conciliación | Crédito de M-18; D-01 §7.9, §7.11 |
| CRM | Relación con clientes | General, opcional | Prospectos, interacciones, actividades, oportunidades, embudos, seguimiento | Nuevo |
| REP | Reportes y analítica | Transversal, solo lectura | Reportes por área, tableros, exportación | Reportes de M-17 |
| FIS | Fiscal México | Localización | CFDI 4.0, PAC, factura global, notas de crédito, claves SAT | M-12 |
| AUT | Extensión automotriz | Extensión de giro sobre CAT y TER | Taxonomía vehicular, partes OEM, compatibilidad, referencias cruzadas, buscador y navegación por vehículo, vehículos del cliente | M-02, M-04, M-05, M-06 |
| TAL | Taller y servicio | Operativo de giro | Recepción, órdenes de servicio, diagnóstico, presupuesto y autorización, técnicos, bahías, ejecución, calidad, entrega, garantías, agenda, expediente por unidad | M-19, M-20, M-21 |

Módulos futuros que conservan su lugar en el mapa: contabilidad (M-22), nómina y recursos humanos, canales en línea (M-23, Mercado Libre), mensajería e IA (M-08 canal, M-13, M-25), app móvil (M-24), partes usadas (M-09, extensión de AUT), sitio comercial (M-01), flotillas (M-15, repartido entre VEN, FIN y TAL).

## 2. Decisiones de diseño que la propuesta ya toma (a validar en la Fase 3)

1. **Clientes y proveedores son una sola entidad con roles** (TER). El CRM, ventas, compras y taller la referencian; nadie la duplica.
2. **El servicio de mano de obra es un concepto del catálogo comercial**, no una tabla del taller. Así una empresa de servicios puede venderlos sin el módulo de taller y el POS puede cobrarlos.
3. **La extensión automotriz no modifica el catálogo**: agrega tablas propias enlazadas al producto. Una ferretería usa CAT sin AUT.
4. **El vehículo del cliente vive en AUT**, porque lo usan tanto el mostrador (contexto de búsqueda y cotización) como el taller. Queda por decidir si TAL debe poder funcionar con una "unidad" propia cuando AUT no esté activo (DP-08).
5. **Lo fiscal mexicano es un módulo de localización**: ventas emite un documento comercial; FIS lo convierte en CFDI.
6. **El taller depende de ventas y de inventarios; ninguno de los dos depende del taller.** El documento comercial y el movimiento de inventario guardan una referencia genérica a su documento de origen.
7. **El CRM solo depende de TER.** Sus vínculos con ventas y taller son integraciones opcionales por eventos.
8. **Dispositivos y sincronización se agrupan** porque comparten ciclo de vida y propiedad del dato. Si en la Fase 3 resulta mejor, los dispositivos pasan a CORE.

## 3. Mapa de dependencias

```mermaid
flowchart TB
    subgraph Transversal
        CORE[CORE Núcleo]
        SYN[SYN Sincronización y dispositivos]
        REP[REP Reportes]
    end
    subgraph General
        TER[TER Terceros]
        CAT[CAT Catálogo]
        INV[INV Inventarios]
        COM[COM Compras]
        VEN[VEN Ventas]
        POS[POS Caja]
        FIN[FIN Finanzas]
        CRM[CRM]
    end
    subgraph Localización y giro
        FIS[FIS Fiscal México]
        AUT[AUT Extensión automotriz]
        TAL[TAL Taller]
    end
    TER --> CORE
    CAT --> CORE
    SYN --> CORE
    INV --> CAT
    COM --> TER
    COM --> CAT
    COM --> INV
    VEN --> TER
    VEN --> CAT
    VEN -.-> INV
    VEN -.-> FIN
    POS --> VEN
    FIN --> TER
    CRM --> TER
    FIS --> VEN
    AUT --> CAT
    AUT --> TER
    TAL --> TER
    TAL --> CAT
    TAL --> AUT
    TAL --> INV
    TAL --> VEN
    TAL -.-> CRM
    CRM -.-> VEN
    REP -.-> General
```

Línea continua: dependencia obligatoria. Línea punteada: integración opcional. El grafo de dependencias obligatorias no tiene ciclos.

## 4. Matriz preliminar de dependencias

| Origen → Depende de | Tipo | Motivo | Datos | Si se desactiva el módulo del que depende |
|---|---|---|---|---|
| CRM → TER | Obligatoria | El CRM trabaja sobre terceros | Cliente, contactos | No aplica: TER es base |
| VEN → INV | Opcional por empresa | Validar existencia y dar salida | Disponibilidad, movimientos | Ventas opera sin control de existencias (empresa de servicios) |
| VEN → FIN | Opcional | Venta a crédito | Límite, saldo | Solo ventas de contado |
| TAL → TER | Obligatoria | Toda orden tiene cliente | Cliente | No aplica |
| TAL → AUT (vehículos) | Obligatoria en el giro automotriz | La orden es sobre una unidad | Vehículo | Por decidir: unidad propia del taller |
| TAL → INV | Obligatoria si se usan refacciones del almacén | Reserva y consumo | Reservas, salidas | El taller solo vende mano de obra |
| TAL → VEN | Obligatoria para cobrar | Documento comercial | Líneas a cobrar | El taller opera sin cobro integrado |
| TAL → CRM | Opcional | Recordatorios y seguimiento | Eventos de la orden | Sin seguimiento automático |
| COM → INV | Obligatoria para productos | La recepción genera entradas | Movimientos | Compras solo de servicios y gastos |
| COM → TER | Obligatoria | Toda compra tiene proveedor | Proveedor | No aplica |
| FIS → VEN | Obligatoria | Factura sobre documentos comerciales | Documento, líneas, impuestos | No aplica |
| POS → VEN | Obligatoria | La caja cobra documentos de venta | Documento, pagos | No aplica |

Regla para desactivar: un módulo desactivado deja de ofrecer operaciones nuevas; sus datos se conservan y siguen siendo consultables por los módulos que los referencian. La matriz completa, con las consecuencias detalladas, se entrega en la Fase 3.

## 5. Verificación de cobertura

| Módulos de D-02 | Destino | ¿Cubierto? |
|---|---|---|
| M-01 | Sitio comercial (futuro) | Sí |
| M-02, M-04, M-05, M-06 | AUT | Sí |
| M-03 | CAT + AUT (vínculo con OEM) | Sí |
| M-07 | INV + SYN | Sí |
| M-08 | VEN (cotización) + mensajería (canal) | Sí |
| M-09 | Extensión de AUT (futuro) | Sí |
| M-10 | VEN + POS | Sí |
| M-11 | INV + COM + TER | Sí |
| M-12 | FIS | Sí |
| M-13, M-25 | Mensajería e IA (futuro) | Sí |
| M-14 | Sin definición en las fuentes | **Pendiente (DP-31)** |
| M-15 | INV, VEN, FIN, TAL, contabilidad | Sí, repartido |
| M-16 | SYN + POS (periféricos) | Sí |
| M-17 | CORE + CAT + REP | Sí |
| M-18 | TER + CORE + FIN + AUT | Sí |
| M-19, M-20, M-21 | TAL | Sí |
| M-22 | Contabilidad (futuro) | Sí |
| M-23 | Canales en línea (futuro) | Sí |
| M-24 | Canal móvil (futuro) | Sí |
| M-26 | SYN + CORE | Sí |
| Nómina y recursos humanos | Nómina (futuro) | Sí |

Secciones de D-01 sin módulo en D-02 y ahora con destino: compras completas (COM), cuentas por pagar y tesorería (FIN), pedidos (VEN).

## 6. Qué cambia respecto de la organización actual

- Los 26 módulos M de D-02 son en su mayoría **pantallas o funciones**; los 14 módulos propuestos son **áreas de responsabilidad** con datos propios.
- Los identificadores M-nn y RN-nn se conservan como referencia de origen en la trazabilidad.
- Las reglas RN-01 a RN-28 no cambian; en la Fase 2 cada una se asigna a un módulo como BR-MOD-nnn con referencia a su RN.
