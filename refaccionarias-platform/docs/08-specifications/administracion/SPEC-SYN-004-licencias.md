# SPEC-SYN-004 — Licencias

| | |
|---|---|
| Módulo | CORE (`core_licencia` y sus efectos); SYN la transporta; el portal la emite |
| Entrega | V1. La verificación en la sucursal puede adelantarse: no necesita el central |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-140); **no se programa hasta V1** |
| Depende de | SPEC-CORE-001, SPEC-CORE-002, SPEC-SYN-001; SPEC-SYN-002 y 003 para la emisión desde el portal |
| Decisiones | DEC-040, DEC-095, DEC-117, DEC-134 y DEC-138; ADR-016; DP-27 **abierta** |

## 1. Objetivo

Que la plataforma se pueda vender de la forma que se decida después, sin volver a programar, y que una licencia **nunca** deje a un negocio sin vender ni sin sus datos.

## 2. Alcance

**Incluye:**
- un modelo de licencia por **derechos** que cubre sucursal, PC, usuario y módulos, con renta, pago único o prueba, solos o combinados;
- la licencia firmada y su verificación sin internet;
- estados, periodo de gracia y efectos;
- reloj equivocado o manipulado, cambio de equipo y servidores duplicados;
- emisión, renovación, ampliación, cambio y revocación;
- entrega por sincronización o por archivo.

**No incluye:**
- cobros, tarjetas y facturas de la licencia: se registra que está pagada; el cobro es por fuera (DEC-138);
- precios, descuentos, días de gracia y topes: son del negocio y van como parámetro o como dato de cada licencia;
- protección contra quien modifique el programa. El repositorio es público (DEC-134) y cualquiera puede compilarlo sin la comprobación. La licencia ordena a los clientes honestos; lo demás es contrato, soporte y actualizaciones.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CORE-019; usa FR-CORE-014 (habilitar módulos) |
| Reglas | BR-CORE-003, BR-CORE-008; las reglas propuestas de §4 |
| Historias | US-SYN-014 |
| Decisión pendiente | DP-27 |

## 4. Reglas propuestas

Se numeran al aprobar; hoy son propuesta (DEC-138, punto 3).

1. **La venta no se detiene.** Sin licencia, con licencia vencida o con una licencia dañada, la sucursal vende, cobra, corta, devuelve, compra, recibe, factura, cuenta inventario, consulta, imprime, respalda, restaura y exporta.
2. **Los datos son del negocio.** Ningún estado de licencia cifra, oculta o borra datos. La exportación nunca se limita.
3. **Lo que la licencia limita es crecer**, no operar: agregar sucursales, PCs o usuarios por encima de lo contratado, y activar módulos nuevos.
4. **Reponer no es crecer.** Cambiar una PC descompuesta o el servidor siempre se puede.
5. **Nada se apaga de golpe.** Antes de cualquier límite hay aviso, gracia y un mensaje que dice qué hacer.
6. **Ante la duda, vigente.** Si el servidor no puede saber si la licencia venció (reloj dudoso, archivo ilegible), se comporta como vigente y avisa.

## 5. Modelo

### 5.1 Derechos

Una licencia es una lista de derechos. El modelo de venta es **qué derechos se ponen**, no código.

| Campo | Valores | Ejemplo |
|---|---|---|
| `tipo` | `modulo`, `limite`, `servicio` | `limite` |
| `codigo` | Módulo (`ven`, `tal`…), lo que se cuenta (`sucursales`, `pcs`, `usuarios`) o servicio (`portal`, `actualizaciones`, `soporte`) | `pcs` |
| `valor` | Entero, o nulo: sin tope. No aplica a módulos | `5` |
| `alcance` | `organizacion`, `empresa` o `sucursal`, con su identificador | Sucursal centro |
| `modalidad` | `renta`, `pagoUnico`, `prueba`, `cortesia` | `renta` |
| `desde`, `hasta` | Fechas; `hasta` nulo no vence | |
| `graciaDias` | Entero; lo fija quien emite | Pendiente del negocio (N3) |

**Cómo se combinan:**
- Los módulos se suman: basta un derecho vigente que lo incluya. Las dependencias obligatorias van incluidas: quien contrata `tal` tiene `ven`, `cat` y `ter`.
- Los topes del mismo código y alcance **se suman**: «5 PCs» más «2 PCs adicionales» son 7. Un tope nulo gana.
- Si hay tope en la organización y en la sucursal, se cumplen los dos.
- Lo que no se menciona **no se limita**. Una licencia por módulos no cuenta PCs.

### 5.2 Los modelos de venta, con los mismos campos

| Modelo | Derechos |
|---|---|
| Por sucursal, en renta mensual | `limite/sucursales = 1`, renta, `hasta` fin del periodo |
| Por PC | `limite/pcs = n` por sucursal |
| Por usuario | `limite/usuarios = n` por organización |
| Por módulos | Un derecho `modulo` por cada uno |
| Pago único con un año de actualizaciones | Módulos `pagoUnico` sin vencimiento, más `servicio/actualizaciones` con `hasta` |
| Prueba de todo | Módulos `prueba` con `hasta` |
| Combinado | Base por sucursal en renta, más taller en pago único, más dos PCs adicionales |

### 5.3 Qué se cuenta

| Código | Cuenta | No cuenta |
|---|---|---|
| `sucursales` | Sucursales activas con enlace, o la propia si no hay central | Suspendidas y dadas de baja |
| `pcs` | PCs `activa` y `pendiente` (SPEC-SYN-001) | Suspendidas y revocadas |
| `usuarios` | Usuarios activos con algún rol | Desactivados; operadores de la plataforma |

Se cuenta al **agregar**, no en cada petición. La comprobación es una lectura dentro de la transacción del alta.

### 5.4 Tablas

`core_licencia` ya está prevista en `catalogo-tablas.md` (V1).

| Tabla | Contenido |
|---|---|
| `core_licencia` | Documento firmado completo, número, organización, emitida en, estado (`activa`, `sustituida`, `revocada`), recibida por (`sincronizacion`, `archivo`), instalada por |
| `core_licencia_tiempo` | La última hora confiable, la mayor hora vista, los días de operación desde la última hora confiable y la marca de reloj dudoso |
| `core_licencia_emision` (solo central) | Quién emitió, plantilla, notas comerciales y referencia del pago externo, sin datos de tarjeta |

Los derechos no tienen tabla en la sucursal: se leen del documento firmado y se guardan en memoria. Editar la base no cambia la licencia.

## 6. La licencia firmada

```json
{ "formato": 1, "licenciaId": "…", "numero": 7, "sustituyeA": 6,
  "organizacionId": "…", "emitidaEn": "2026-12-15T00:00:00Z",
  "horaDeEmision": "2026-12-15T00:00:00Z",
  "derechos": [ { "tipo": "limite", "codigo": "pcs", "valor": 5,
                  "alcance": { "nivel": "sucursal", "id": "…" },
                  "modalidad": "renta", "desde": "2026-12-15", "hasta": "2027-01-14",
                  "graciaDias": 0 } ],
  "contacto": "texto que se muestra para renovar" }
```

Los valores del ejemplo son ilustrativos: ninguno es una propuesta comercial.

- **Firma:** ECDSA P-256 con SHA-256, la misma que ya usa el producto para las PCs (ADR-016), sin bibliotecas nuevas. Se firman los **bytes exactos** del documento codificado (`documento.firma`, en base64url), de modo que el orden de las claves no importa.
- **Dos niveles de llave:** una llave **raíz**, que se guarda fuera de línea y no está en ningún servidor, firma la llave **de emisión**, que usa el central y tiene vencimiento. La aplicación trae la raíz pública y una de reserva. Si roban la de emisión, se emite otra sin actualizar las sucursales, y la lista de llaves anuladas viaja con la licencia.
- **Atada a la organización**, no al equipo. No se toma la huella del equipo: un disco cambiado no debe dejar a nadie sin licencia. El servidor se reconoce por su clave de enlace (SPEC-SYN-002 §10).
- **El número solo sube.** Una licencia con número menor al instalado se rechaza: no se puede reinstalar una vieja más generosa.
- **Sin datos personales** ni precios dentro del documento.

## 7. Estados y efectos

```mermaid
stateDiagram-v2
    [*] --> SinLicencia
    SinLicencia --> Vigente: instalar
    Vigente --> PorVencer: faltan pocos días
    PorVencer --> Vigente: renovar
    PorVencer --> EnGracia: pasa la fecha
    EnGracia --> Vigente: renovar
    EnGracia --> Vencida: termina la gracia
    Vencida --> Vigente: renovar
```

El estado es **de cada derecho**, no de toda la licencia: puede vencer el taller y seguir vigente lo demás.

| | Vigente / por vencer | En gracia | Vencida o sin licencia |
|---|---|---|---|
| Vender, cobrar, cortar, devolver, comprar, recibir, inventario, facturar | Sí | Sí | **Sí** |
| Consultar, imprimir, exportar, respaldar, restaurar | Sí | Sí | **Sí** |
| Reponer una PC o el servidor | Sí | Sí | **Sí** |
| Terminar lo abierto en un módulo vencido (órdenes de taller, conteos) | Sí | Sí | **Sí, hasta cerrarlo** |
| Empezar documentos en un módulo opcional vencido (por ejemplo, taller) | Sí | Sí | *Por decidir* (N2). Propuesta: sí, con aviso |
| Agregar PCs, usuarios o sucursales | Hasta el tope | Hasta el tope | No, salvo reponer |
| Habilitar un módulo nuevo | Los contratados | Los contratados | No |
| Portal | Completo | Completo, con aviso | *Por decidir* (N4). Propuesta: solo consulta |
| La sucursal sigue enviando al central | Sí | Sí | Sí; nada se borra |
| Actualizaciones | Según el derecho | Sí | Solo correcciones de seguridad (propuesta) |

**Avisos:**
- El aviso es una franja para administradores, con la fecha y a quién llamar. **El cajero y el cliente en el mostrador no ven nada**: ni franja, ni leyenda en el ticket.
- Cuándo empiezan los avisos es parámetro (valor de prueba: 15 días).

**Pasarse del tope** (por ejemplo, al renovar con menos PCs): nadie se apaga. No se agregan más y el administrador ve cuáles sobran para elegir.

## 8. Contratos

| Operación | Ruta | Permiso |
|---|---|---|
| Ver la licencia y el uso | `GET /core/licencia` → `{ estado, numero, organizacion, derechos: [ { tipo, codigo, alcance, valor, usado, modalidad, hasta, estado } ], avisos, reloj, contacto }` | `core.parametro.editar`; el canal expone a todos solo si hay aviso para su rol |
| Instalar desde archivo | `POST /core/licencia` (texto o archivo) → 200 con lo anterior | `core.modulo.habilitar` |
| Comprobar sin instalar | `POST /core/licencia/comprobar` | `core.modulo.habilitar` |
| Emitir, renovar, ampliar, sustituir, revocar (central) | `POST /portal/licencias`; `POST /{id}/renovar`, `/sustituir`, `/revocar`; `GET /{id}/archivo` | `core.plataforma.administrar`, con segundo factor repetido |
| Plantillas (central) | `GET`, `POST`, `PUT /portal/licencias/plantillas` | `core.plataforma.administrar` |
| Comandos del servidor | `instalar-licencia <archivo>` en la sucursal; `emitir-licencia` en el equipo de quien emite, para antes de que exista el portal | Acceso al servidor |

**Contrato en proceso:** `Core.Contratos.ILicencias`
- `PuedeAgregarAsync(codigo, alcance)` → sí, o el motivo con `tope` y `usado`;
- `ModuloContratadoAsync(modulo, alcance)`;
- `EstadoAsync()`.

Lo llaman solo las altas y la habilitación de módulos: `RegistrarDispositivo`, el alta de usuario, el alta de sucursal y `HabilitarModulo`. **VEN, POS, INV, COM, FIN y FIS no lo llaman nunca**, y una prueba de arquitectura lo vigila.

**Errores:** 422 `core.licencia.no_valida` (firma, formato u otra organización, con motivo en palabras); 409 `core.licencia.numero_anterior`; 422 `core.licencia.tope_alcanzado` `{ codigo, tope, usado, contacto }`; 422 `core.licencia.modulo_no_contratado`.

## 9. Flujos

### 9.1 Instalar y renovar
1. El operador emite con una plantilla o a la medida. Ve cómo queda antes de firmar.
2. **Con enlace,** la licencia baja en el siguiente latido. **Sin enlace,** se descarga el archivo y se carga en la sucursal por la pantalla o con el comando.
3. La sucursal comprueba formato, cadena de firmas, organización y número. Si está bien, sustituye a la anterior en una transacción y queda en bitácora. Si no, sigue con la que tenía.

### 9.2 Antes de la primera licencia
Una instalación nueva opera **sin licencia y sin límites** durante la preparación. El plazo, si lo hay, es decisión del negocio (N5). Las instalaciones de E1 que ya existan se comportan igual: la actualización que traiga las licencias no puede limitar a quien ya opera.

### 9.3 El reloj
La equivocación es más común que la trampa: una pila agotada devuelve el equipo a 2010, y un dedazo lo manda a 2062. Por eso no basta con «si la fecha pasó, venció».

1. **Hora confiable:** la que trae firmada la licencia y la que da el central en cada latido.
2. **Reloj atrasado** (menor a la mayor hora vista, más una tolerancia): para la licencia se usa la mayor hora vista. Atrasar el reloj no alarga nada. Se avisa al administrador, porque además arruina las fechas de las ventas.
3. **Reloj adelantado** (salta más de lo creíble para los días que el servidor ha operado desde la última hora confiable): la hora es **dudosa**. No vence nada por una hora dudosa. Se avisa y se espera a que el central la confirme o a que el reloj se corrija. La mayor hora vista **no** se guarda con una hora dudosa: si se guardara, corregir el reloj no arreglaría nada.
4. **Sin internet por mucho tiempo:** la sucursal cuenta los días en que de verdad operó. Alcanza para vencer una renta sin que el central intervenga.
5. Restaurar un respaldo regresa estos contadores. Se acepta: gana días quien restaura. No vale la pena molestar a quien tuvo una falla.

Los umbrales son parámetros técnicos (valores de prueba: tolerancia de 24 horas; salto creíble, los días operados más 7).

### 9.4 Cambio de equipo
- **Con respaldo:** la restauración trae la licencia y la identidad. No se pide permiso a nadie (regla 4). El central ve la época nueva y deja fuera al equipo viejo (SPEC-SYN-002 §8.9).
- **Sin respaldo, con central:** código de enlace nuevo desde el portal; la licencia baja sola.
- **Sin respaldo ni central:** el operador vuelve a emitir el archivo. Lleva la misma organización solo si se recupera su identificador; si no, se emite una nueva.

### 9.5 La misma licencia en dos negocios
- Con enlace: los servidores duplicados se detectan por la época, y una sucursal de más, por el tope al enlazar.
- Sin enlace: no se detecta. Se acepta.

Nunca se apaga nada de forma automática por sospecha: se avisa al operador y lo resuelve una persona.

### 9.6 Revocar
Solo para una licencia emitida por error o un fraude comprobado. Viaja por el latido o en la siguiente licencia. El efecto es el de **vencida**, nunca más.

## 10. Excepciones

| Situación | Tratamiento |
|---|---|
| Archivo de licencia dañado o ilegible en la base | Se usa la última copia buena en disco; si tampoco, «sin licencia» con aviso. Se sigue operando |
| La llave de emisión venció | Las licencias que firmó **mientras era válida** siguen valiendo |
| Se pierde la llave raíz | La de reserva, que ya está en la aplicación. Procedimiento escrito y probado antes de la primera venta |
| Dos altas a la vez con un lugar disponible | Se serializan; la segunda recibe `tope_alcanzado` |
| El cliente agrega una sucursal sin internet | Necesita el central para enlazar; no aplica |
| Falla la comprobación de licencia por un error del programa | Se registra y se deja pasar. Una falla nuestra no limita al cliente |

## 11. Seguridad

- La llave raíz no está en el repositorio, ni en la integración continua, ni en el servidor central. Dos copias fuera de línea, en lugares distintos. Quién la guarda es la duda N7.
- La llave de emisión vive en el central, fuera de la base, y solo la usa la emisión. Cada uso queda en auditoría.
- Emitir pide repetir el segundo factor.
- Un intruso en el central podría emitir licencias, pero no apagar negocios: el peor estado posible es «vencida», y con ella se vende.
- El texto de `contacto` es texto plano, sin enlaces activos, para que no sirva de engaño.

## 12. Pruebas

| Caso | Dado, cuando, entonces |
|---|---|
| CP-SYN-100 | Dada una licencia vencida, cuando se recorre la venta completa (vender, cobrar, facturar, devolver, cortar, respaldar y exportar), entonces todo funciona |
| CP-SYN-101 | Dada una licencia vencida y una PC descompuesta, cuando se revoca y se activa otra, entonces se puede |
| CP-SYN-102 | Dado cada modelo de §5.2, entonces se expresa solo con derechos y los topes se calculan como dice §5.1 |
| CP-SYN-103 | Dado un documento con un carácter cambiado, entonces se rechaza y sigue la anterior |
| CP-SYN-104 | Dada la licencia 6 sobre la 7, entonces 409 |
| CP-SYN-105 | Dado el reloj un año atrás, entonces la renta vence cuando debía |
| CP-SYN-106 | Dado el reloj en 2062 y después corregido, entonces la licencia sigue vigente en los dos momentos |
| CP-SYN-107 | Dado el servidor sin internet durante toda la renta, entonces entra en gracia y vence, y sigue vendiendo |
| CP-SYN-108 | Dada una licencia de otra organización, entonces se rechaza |
| CP-SYN-109 | Dada una renovación con menos PCs que las activas, entonces ninguna se apaga y no se agregan más |
| CP-SYN-110 | Dados VEN, POS, INV, COM, FIN y FIS, entonces ninguno depende de `ILicencias` (prueba de arquitectura) |
| CP-SYN-111 | Dada una instalación de E1 que se actualiza, entonces nada se limita |

**Mutaciones que deben morir:** no verificar la firma; aceptar un número menor; guardar la hora dudosa como la mayor vista; contar las PCs revocadas; consultar la licencia al vender.

## 13. Plan técnico

| Elemento | Detalle |
|---|---|
| Dominio | `Licencia`, `Derecho`, `TiempoDeLicencia`; cálculo puro de derechos efectivos, con tabla de casos |
| Casos de uso | `InstalarLicencia`, `ComprobarLicencia`, `ConsultarLicencia`, `EmitirLicencia`, `RevocarLicencia` |
| Modifica | Alta de PC (SYN), alta de usuario y habilitación de módulos (CORE), alta de sucursal (portal) |
| Interfaz | Sección «Licencia» en administración; franja de aviso para administradores; emisión en el portal |
| Migraciones | `core_licencia` y `core_licencia_tiempo`; en el central, `core_licencia_emision` |

**Orden:** 1) formato, firma y verificación; 2) cálculo de derechos; 3) reloj; 4) pantalla y archivo; 5) topes en las altas; 6) emisión en el portal; 7) entrega por latido. Los pasos 1 a 5 no necesitan el central.

## 14. Preguntas abiertas

**Técnicas**
- **T1.** ECDSA P-256, igual que las PCs. Recomendación: sí.
- **T2.** Llave raíz fuera de línea más llave de emisión. Recomendación: sí; con una sola llave en el servidor, un robo obliga a actualizar todas las sucursales.
- **T3.** `core_modulo_habilitado` es por empresa (`core/0005:342`) y la licencia admite módulos por sucursal. Recomendación: agregar el nivel de sucursal cuando se venda así.

**De negocio** (para Ortega, por importancia)
- **N1.** ¿Confirma que una licencia vencida nunca detiene la venta ni esconde la información? Recomendación: sí. Un negocio parado por un pago atrasado es un cliente perdido y un riesgo legal.
- **N2.** Si vence un módulo adicional, como el taller, ¿se pueden seguir abriendo órdenes nuevas? Recomendación: sí, con aviso al administrador, al menos con los primeros clientes.
- **N3.** ¿Cuántos días después de vencer se espera antes de limitar? No se inventa. Recomendación: que cubra un fin de semana largo y el tiempo en que se refleja una transferencia.
- **N4.** Si un cliente no paga, ¿puede seguir entrando al portal? Recomendación: solo a consultar, y sus sucursales siguen mandando su información.
- **N5.** ¿La prueba gratis tiene límite de días? ¿Incluye todo? Recomendación: todo incluido y con fecha de término, sin borrar nada al terminar.
- **N6.** Quien compra con pago único, ¿recibe actualizaciones para siempre o por un tiempo? Recomendación: por un tiempo; las correcciones de seguridad, siempre.
- **N7.** ¿Quién guarda la llave maestra con la que se firman las licencias y dónde está la segunda copia? Recomendación: usted, en dos memorias cifradas en lugares distintos.
- **N8.** ¿Con qué modelo se vende al primer cliente? No detiene nada: se configura al emitir.

## 15. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | | Pendiente |
