# Arquitectura general

Fase 3 — 2026-11-29 — Estado: aprobado como línea base (DEC-056); los trece ADR que lo sustentan están Aceptados desde el 2026-11-30 (DEC-059).

## 1. Resumen

Un **monolito modular** por sucursal: una aplicación ASP.NET Core que contiene todos los módulos habilitados, una base MySQL local y una aplicación web Angular que las terminales abren desde el servidor de la sucursal. Los servicios centrales (V1) son **el mismo código** desplegado en otro modo, que recibe eventos de las sucursales y distribuye catálogos y configuración.

Decisiones que lo sostienen: ADR-001 (monolito modular), ADR-002 (un solo stack), ADR-003 (MySQL, una base por sucursal), ADR-009 (sincronización por eventos), ADR-012 (operación sin conexión nivel 1).

## 2. Evaluación de la tecnología de referencia

D-15 §4 pide evaluar las decisiones previas.

| Decisión de referencia | Ventajas | Riesgos | Veredicto |
|---|---|---|---|
| Angular como aplicación web progresiva | Una sola aplicación para escritorio, tableta y teléfono; sin instalación en terminales; estructura por módulos de carga diferida que refleja los módulos de negocio | Sin acceso directo a impresoras térmicas y cajón; una aplicación progresiva no da por sí sola operación sin servidor | Se mantiene. Impresión por el navegador en E1; agente local de impresión como mejora si se requiere (pendiente de prueba con el equipo del cliente) |
| ASP.NET Core Web API en C# | Maduro, multiplataforma, buen soporte de transacciones y de tareas en segundo plano; tipado fuerte que ayuda a vigilar fronteras de módulo | Requiere disciplina para que el monolito no se vuelva una masa sin fronteras | Se mantiene, con pruebas automáticas de arquitectura (NFR-MAN-01) |
| MySQL | Conocido, sin costo de licencia, suficiente para el volumen de una sucursal; transacciones e integridad referencial | Las fuentes mezclan MySQL y MariaDB (C-02); divergen en funciones (JSON, expresiones de tabla comunes, tipos) | MySQL 8 como único motor soportado (DEC-042, ADR-003) |
| Local-first, API y base por sucursal | La sucursal opera sin internet; latencia mínima en mostrador | Cada sucursal es un servidor que respaldar, actualizar y vigilar; la consistencia entre sucursales es eventual | Se mantiene. Es la decisión más cara de operar; se compensa con instalación repetible, respaldo automático y monitoreo (NFR-INS-01, NFR-RES-01, NFR-OBS-03) |
| Varias cajas contra la misma API local | Una sola fuente de existencia y de folios en la sucursal | El servidor de la sucursal es punto único de falla | Se mantiene; la recuperación se cubre con RPO y RTO, no con modo emergencia (DEC-038) |
| Servicios centrales opcionales | La primera sucursal no depende de nada externo | Dos despliegues que mantener compatibles | Mismo código, dos modos (ADR-002) |
| Laravel para el portal (D-01) | Hosting barato | Dos lenguajes, reglas duplicadas | Se descarta (DEC-037) |

## 3. Contexto (C4 nivel 1)

```mermaid
flowchart TB
    subgraph Personas
        P1[Personal de mostrador y caja]
        P2[Personal de almacén]
        P3[Personal de taller]
        P4[Administración y dirección]
        P5[Cliente final]
    end
    S[Plataforma ERP + CRM]
    E1[PAC: timbrado de CFDI]
    E2[Correo electrónico]
    E3[Terminal bancaria: sin integración en E1]
    E4[Almacenamiento externo de respaldos]
    E5[Mensajería y canales en línea: futuro]
    P1 --> S
    P2 --> S
    P3 --> S
    P4 --> S
    P5 -. autoriza presupuestos, firma .-> S
    S --> E1
    S --> E2
    S -. referencia capturada .-> E3
    S --> E4
    S -.-> E5
```

## 4. Contenedores (C4 nivel 2)

```mermaid
flowchart TB
    subgraph Sucursal [Sucursal: red local]
        T1[Terminales: navegador con la aplicación Angular]
        API[Servidor de sucursal: ASP.NET Core, monolito modular]
        DB[(MySQL local)]
        FS[(Archivos: fotos, firmas, PDF, XML)]
        JOB[Tareas en segundo plano: mismo proceso]
        T1 -- HTTPS en red local --> API
        API --> DB
        API --> FS
        JOB --> DB
    end
    subgraph Central [Servicios centrales: V1]
        CAPI[Servidor central: mismo código, modo central]
        CDB[(MySQL central)]
        CWEB[Consola central: Angular]
        CWEB --> CAPI
        CAPI --> CDB
    end
    API -- eventos: HTTPS saliente --> CAPI
    CAPI -- catálogos y configuración por versión --> API
    API --> PAC[PAC]
    API --> BK[Respaldo externo cifrado]
```

Puntos clave:

- La terminal no guarda datos de negocio. Todo vive en el servidor de la sucursal (ADR-012).
- La sucursal siempre inicia la comunicación con el nivel central (conexiones salientes). No se exponen puertos de la sucursal a internet, salvo en una sucursal instalada en un servidor público: ahí el 443 solo atiende a las IP o rangos permitidos y el 80 solo al emisor de certificados (DEC-342).
- Las tareas en segundo plano corren dentro del mismo proceso: vencimientos, cola de timbrado, envío de eventos, respaldos, verificación de saldos.

## 5. Componentes (C4 nivel 3): el servidor de sucursal

```mermaid
flowchart TB
    subgraph Host [Anfitrión]
        MW[Canal de peticiones: TLS, dispositivo, usuario, sucursal, permiso, idempotencia, correlación]
    end
    subgraph Transversal
        CORE
        SYN
    end
    subgraph General
        TER
        CAT
        INV
        COM
        VEN
        POS
        FIN
        CRM
        REP
    end
    subgraph Extensiones
        FIS
        AUT
        TAL
    end
    MW --> General
    MW --> Extensiones
    MW --> Transversal
    General --> CORE
    Extensiones --> General
    Extensiones --> CORE
```

Cada módulo tiene la misma forma interna (detalle en `arquitectura-modular.md`): contratos públicos, aplicación, dominio e infraestructura. Solo los contratos son visibles para otros módulos.

## 6. Arquitectura lógica por capas dentro de un módulo

| Capa | Contiene | Depende de |
|---|---|---|
| Contratos | Interfaces de servicio que otros módulos pueden llamar, eventos que el módulo publica, datos de intercambio | Nada del módulo |
| Interfaz HTTP | Controladores, validación de entrada, mapeo a casos de uso | Aplicación |
| Aplicación | Casos de uso, transacciones, autorización, publicación de eventos | Dominio, contratos de otros módulos |
| Dominio | Entidades, reglas de negocio, máquinas de estado | Nada externo |
| Infraestructura | Acceso a datos, adaptadores externos | Dominio |

## 7. Arquitectura física de una sucursal

| Elemento | Especificación mínima propuesta | Nota |
|---|---|---|
| Servidor | 4 núcleos, 16 GB, disco de estado sólido de 256 GB, sistema de 64 bits | Sistema operativo PENDIENTE (NFR-COM-02) |
| Energía | Respaldo de energía para servidor y equipo de red, con apagado ordenado | Sin esto la disponibilidad no es alcanzable |
| Red | Local cableada para cajas; inalámbrica para tabletas de taller y bodega | |
| Terminales | Equipo con navegador vigente | |
| Respaldo | Segundo disco o equipo local, más copia externa cifrada | NFR-RES-01, NFR-RES-02 |
| Certificado | Certificado para HTTPS en red local, emitido por una autoridad propia de la instalación | NFR-SEG-02 |

Las fuentes mencionan un equipo dedicado tipo "Mini Rack" (CAP-172) como evolución; no cambia la arquitectura.

## 8. Vistas detalladas

| Vista | Documento |
|---|---|
| Núcleo | `arquitectura-core.md` |
| Módulos y dependencias | `arquitectura-modular.md` |
| Organización, empresa y sucursal | `arquitectura-multiempresa.md` |
| Operación local y sin conexión | `arquitectura-local-first.md` |
| Seguridad y operación | `arquitectura-seguridad.md` |
| Sincronización | `arquitectura-sincronizacion.md` |
| Integraciones externas | `integraciones.md` |
| API | `catalogo-api.md` |
| Datos | `../05-data-model/` |
| Decisiones | `adr/` |

## 9. Cómo crece sin rehacerse

| Necesidad futura | Qué cambia | Qué no cambia |
|---|---|---|
| Más sucursales | Se instala otro servidor de sucursal y se activa el envío de eventos | Código y esquema |
| Otro giro (ferretería, servicios) | Se habilitan los módulos generales sin AUT ni TAL; si hace falta, una extensión nueva | Núcleo y módulos generales |
| Otro país | Un módulo de localización nuevo en lugar de FIS | Ventas |
| Un módulo con carga muy distinta | Se extrae a un servicio aparte: sus contratos ya son la frontera | Los demás módulos |
| Organización que prefiere todo en la nube | El servidor de sucursal se hospeda; las terminales lo alcanzan por internet | Código; se pierde la operación sin internet |

## 10. Riesgos de arquitectura

| Riesgo | Mitigación |
|---|---|
| Fronteras de módulo que se erosionan | Pruebas automáticas de arquitectura en cada integración; revisión de contratos |
| Servidor de sucursal sin atención técnica | Instalación repetible, respaldo y actualización automáticos, alertas |
| Esquema distinto entre sucursales por actualizaciones desfasadas | Eventos con versión; el central acepta una versión menor anterior (NFR-ACT-02) |
| Impresión y periféricos desde el navegador | Prueba temprana con el equipo real del cliente; agente local como alternativa |
| Volumen del catálogo automotriz en la búsqueda | Índices y columna normalizada; medir con datos reales antes de optimizar |
