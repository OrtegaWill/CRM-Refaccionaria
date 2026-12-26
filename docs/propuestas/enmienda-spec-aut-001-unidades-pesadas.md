# Enmienda propuesta a SPEC-AUT-001: unidades pesadas y equipo (FR-AUT-012, E2)

> **Estado: Propuesta, SIN APROBAR.** No autoriza a programar (regla dura 1, DEC-032). La aprueba Ortega, no el coordinador. Hasta entonces SPEC-AUT-001 no se edita.
> Redactada el 2026-12-26 en IT-957 (`docs/iteraciones/IT-957.md`).
> **Base:** FR-AUT-012 (PENDIENTE, DP-08); US-AUT-006 y CP-AUT-53; UC-TER-05; DEC-041 (unidad genérica y parametrizada); R-33 (el modelo marca-modelo-año-motor puede no encajar con tractocamión, remolque y maquinaria); SPEC-AUT-001 §12 «Preguntas abiertas» 1, §5.1 «Dudas de negocio» 5, 7 y 8 y «Dudas técnicas» 3; DEC-127 (placa y serie no obligatorias; datos del cliente como parámetros); `EXP/01-discovery/analisis-taller.md` §9, pregunta 1; `EXP/05-data-model/modelo-fisico.md` §«pendientes» 4.
> **Regla de redacción:** ningún valor del negocio (tipos, ejes, suspensiones, posiciones, piezas, motores, nombres de mostrador, formatos) se da por bueno. Todo lo que falta está marcado **«pendiente de dato»** y remite a una pregunta cerrada de §10. Los nombres de tipo de unidad que aparecen son los que ya cita FR-AUT-012; no son una semilla.

## 1. Objetivo

Que el mostrador y el taller registren y encuentren partes para lo que realmente atiende el cliente de validación (suspensión y vehículo pesado, `diagnostico-actual.md`): unidades que no son automóviles, que pueden no tener placa ni número de serie, que se miden por kilómetros u horas y cuya pieza puede depender de datos distintos del motor (número de ejes, tipo de suspensión), sin romper la regla de que la compatibilidad solo sale de la tabla de aplicaciones (BR-AUT-001). Requisito: **FR-AUT-012**.

## 2. Lo que ya existe y no cambia (verificado en `origin/main`, 2026-12-26)

| Pieza | Estado | Fuente |
|---|---|---|
| Tipo de unidad configurable por empresa, con su medida de uso (`kilometros`, `horas`) | Construido: `ter_tipo_unidad (clave, nombre, medida_uso, activo)`, sin semilla | `ter/0001`; diccionario §`ter_tipo_unidad` |
| Unidad con `medida_uso` y `lectura_uso` | Construido; «quién manda, el tipo o la unidad» sigue abierto | SPEC-TER-001 §5.1 duda 10 |
| `ter_unidad.identificador` obligatorio, único por empresa y tipo | Construido | diccionario §3 |
| Placa y serie opcionales en el vehículo de la unidad; la serie fuera de 17 caracteres solo avisa (`aut.unidad.serie_no_estandar`) | Construido | SPEC-AUT-001 §5.1 «Vehículo de la unidad»; DEC-127 punto 5 |
| Lectura de uso menor que la anterior: nota en la recepción | Especificado en taller | SPEC-TAL-001 `tal_recepcion.lectura_menor_nota` |
| Lista de verificación y campos obligatorios de recepción por tipo de unidad | Especificado en taller | SPEC-TAL-001 `tal_lista_verificacion`, `tal_recepcion_campo` |
| «Unidad sin placa ni serie: identificador interno generado» | Escrito en SPEC-TAL-001 §8 y en CP-AUT-53, **sin regla de quién lo genera ni con qué formato**; no se halló en el código de TER | búsqueda de texto en `Modulos/Terceros` y `Modulos/Taller` |
| Configuración vehicular = modelo, año, motor y región; `posicion` y `lado` con valores de arranque | Construido | `aut/0001`; DEC-130 punto 4 |

Esta enmienda **no** reabre nada de lo anterior; agrega lo que falta y precisa lo ambiguo.

## 3. Alcance

**Incluye** (todo E2, FR-AUT-012):
1. Tipos de unidad distintos del automóvil, como datos del catálogo de TER, sin nombres en el código (§4, BR-AUT-010).
2. Medición por kilómetros u horas y lectura que retrocede (BR-AUT-011).
3. Unidad sin placa y sin serie: aviso, no bloqueo, e identificador interno (BR-AUT-012).
4. Atributos adicionales de la configuración vehicular (por ejemplo número de ejes o tipo de suspensión) como **catálogo parametrizable** de AUT (BR-AUT-013).
5. Configuración «sin motor por naturaleza» distinta de «motor desconocido» (BR-AUT-014).
6. Posiciones de aplicación que crecen con los ejes, como catálogo (BR-AUT-015).
7. El impacto de lo anterior en `ter_unidad`, `aut_configuracion`, `aut_aplicacion`, el paquete de versiones y la búsqueda (§7 y §8).

**No incluye:** decodificar placa o número de serie (FR-AUT-013); catálogo licenciado; ningún valor sembrado de tipos, ejes, suspensiones, posiciones, piezas ni sinónimos; reglas de ceros decorativos (siguen en SPEC-AUT-001 §12.2); partes usadas (BR-AUT-009, futuro).

## 4. Frontera entre módulos (regla dura 2)

- TER es del núcleo y **no conoce el giro**: el tipo de unidad es un registro de catálogo con clave, nombre y medida de uso; ningún comportamiento del servidor depende de que un tipo se llame «tractocamión» o «remolque». Lo único genérico que se agrega a TER es el identificador interno (BR-AUT-012), que sirve igual para una máquina o un equipo de otro giro.
- Todo lo vehicular (ejes, suspensión, «sin motor», posiciones por eje) vive en AUT, extiende la configuración y llega a TER solo por `aut_unidad_vehiculo` (DEC-054). Dirección de dependencias sin cambios: AUT → TER y AUT → CAT.

## 5. Reglas de negocio propuestas

Numeración libre verificada (`BR-AUT-009` es la última). Todas con estado **PROPUESTO** hasta la aprobación; las que llevan «pendiente de dato» se programan como parámetro vacío.

| Nº | Regla | Base | Pendiente de dato |
|---|---|---|---|
| BR-AUT-010 | El tipo de unidad es un catálogo de la empresa. Ningún tipo viene sembrado y ningún comportamiento depende de su nombre; lo que cambia por tipo (medida por omisión, campos de recepción, atributos que se piden) es configuración | FR-AUT-012, DEC-041, BR-TER-003 | Qué tipos usa el cliente (P-01) |
| BR-AUT-011 | Toda unidad se mide en kilómetros u horas. Una lectura menor que la última conocida no se rechaza: exige nota y queda en bitácora con valor anterior y nuevo | FR-AUT-012, BR-CORE-003, SPEC-TAL-001 `lectura_menor_nota` | Quién manda, el tipo o la unidad (P-07); si la lectura que retrocede pide algo más (P-12) |
| BR-AUT-012 | Una unidad sin placa y sin número de serie se registra; la pantalla avisa y no bloquea. Si no se captura identificador, el servidor asigna uno interno, único por empresa y tipo, que no se reutiliza | FR-AUT-012, US-AUT-006, CP-AUT-53, DEC-127 punto 5, SPEC-TAL-001 §8 | Forma del identificador interno (P-08) |
| BR-AUT-013 | Una configuración vehicular puede llevar atributos adicionales de un catálogo de AUT (ejemplo: número de ejes, tipo de suspensión). Un atributo **no** crea compatibilidad: solo filtra o distingue configuraciones; la compatibilidad sigue saliendo solo de la tabla de aplicaciones | FR-AUT-012, BR-AUT-001, SPEC-AUT-001 §12.1 | Qué atributos y valores existen (P-03); si filtran o distinguen (P-09) |
| BR-AUT-014 | Una configuración puede ser «sin motor» (la unidad no tiene motor), distinta de «motor sin capturar». En una configuración sin motor, BR-AUT-002 no exige motor; las partes que dependen del motor no le aplican | FR-AUT-012, BR-AUT-002 | Qué tipos de unidad no tienen motor (P-05) y qué piezas dependen del motor (P-04) |
| BR-AUT-015 | `posicion` y `lado` de una aplicación son valores de un catálogo parametrizable que extiende los de arranque (DEC-130 punto 4); una aplicación solo usa valores activos del catálogo | FR-AUT-006, FR-AUT-012, DEC-130 | Posiciones por eje (P-10) |

**Sin cambio:** BR-AUT-001 a 008. En particular, ningún atributo, tipo de unidad ni sinónimo vuelve compatible una parte (BR-AUT-001).

## 6. Historias

| Nº | Historia | Requisito y regla | Criterio |
|---|---|---|---|
| US-AUT-006 (existente, se precisa) | Como asesor quiero registrar unidades pesadas y maquinaria, sin placa o sin número de serie, medidas por horas o kilómetros, para atender lo que realmente llega al taller | FR-AUT-012; BR-AUT-010, 011, 012 | CP-AUT-53, CP-AUT-54, CP-AUT-55 |
| US-AUT-006a (nueva) | Como vendedor quiero elegir el vehículo pesado por sus atributos (ejes, suspensión) además de marca, modelo y año, para encontrar el muelle correcto | FR-AUT-012, FR-AUT-009; BR-AUT-013 | CP-AUT-56 |
| US-AUT-006b (nueva) | Como vendedor quiero buscar partes para un remolque sin que el sistema me pida motor, y que sí me lo pida en un tractocamión | FR-AUT-012; BR-AUT-002, BR-AUT-014 | CP-AUT-57 |
| US-AUT-006c (nueva) | Como responsable del catálogo quiero cargar atributos y posiciones por eje en el paquete de versiones, sin duplicar al reimportar | FR-AUT-012, FR-AUT-003; BR-AUT-005, 013, 015 | CP-AUT-58 |

## 7. Criterios de aceptación (pasa o falla)

`CP-AUT-53` existe; `CP-AUT-54` a `58` son nuevos (numeración libre verificada). Los datos de prueba son ficticios y no se presentan como del cliente.

| Nº | Dado / cuando / entonces |
|---|---|
| CP-AUT-53 (precisado) | Dada una unidad sin placa, sin serie y sin identificador capturado, cuando se registra, entonces queda con un identificador interno único por empresa y tipo, y la respuesta trae el aviso `ter.unidad.sin_identificador_externo`; registrar otra igual genera otro identificador, nunca el mismo |
| CP-AUT-54 | Dado un tipo de unidad que se mide en horas, cuando registro una unidad de ese tipo sin `medidaUso`, entonces la unidad se mide en horas (regla de P-07); un `medidaUso` fuera de `kilometros`/`horas` responde 422 |
| CP-AUT-55 | Dada una unidad con lectura 1,000, cuando capturo 900 sin nota, entonces 422 `ter.unidad.lectura_menor_sin_nota`; con nota se guarda y la bitácora tiene 1,000 y 900 |
| CP-AUT-56 | Dadas dos configuraciones del mismo modelo, año y motor que solo difieren en un atributo, cuando navego con el filtro del atributo, entonces solo veo la que coincide y las partes de sus aplicaciones; sin el filtro veo las dos, cada una con sus atributos |
| CP-AUT-57 | Dado un tipo de parte que depende del motor, cuando pido partes para una configuración «sin motor», entonces no hay 422 `aut.configuracion.motor_requerido` y las partes de ese tipo no aparecen; en una configuración con motor sin capturar sí hay 422, como hoy |
| CP-AUT-58 | Dado un paquete con atributos de configuración y posiciones nuevas, cuando lo cargo dos veces con el mismo número y hash, entonces no hay filas repetidas (BR-AUT-005); una aplicación con una posición inexistente o inactiva es error de fila `aut.paquete.valor_no_valido` |

**Mutaciones (DEC-110):** se fijarán en la ficha de construcción. Puntos críticos previstos: BR-AUT-001 (un atributo que vuelve compatible una parte), BR-AUT-002/014 (configuración «sin motor» que deja pasar una con motor sin capturar) y BR-AUT-012 (identificador interno repetido bajo concurrencia).

## 8. Cambios propuestos al modelo de datos, la API y la búsqueda

Nombres de columnas y tablas a confirmar al escribir el modelo físico; migraciones `ter/0005` y `aut/0004` (números a confirmar por el coordinador al reservar).

**8.1 `ter_unidad` y `ter_tipo_unidad` (TER, neutral):**
- `ter_unidad.identificador_generado` (lógico, por omisión 0): marca que el identificador lo asignó el servidor (BR-AUT-012). Generación con un consecutivo por empresa y tipo bajo cerrojo, sin huecos obligatorios; forma pendiente (P-08).
- `POST /ter/unidades`: `identificador` pasa a opcional; si falta, se genera. Respuesta con `advertencias: [ { codigo: "ter.unidad.sin_identificador_externo" } ]` cuando no hay identificador capturado. Nuevo error 422 `ter.unidad.lectura_menor_sin_nota` y campo `notaLectura` en `PUT` (BR-AUT-011).
- `ter_tipo_unidad`: sin columnas nuevas; la medida de uso que ya tiene es la de omisión (sujeto a P-07).

**8.2 `aut_configuracion`:**
- `sin_motor` (lógico, por omisión 0); con 1, `motor` debe ser nulo (CHECK). La llave natural no cambia: `motor_clave` sigue nulo y `sin_motor` la distingue (decisión técnica T-2).
- Respuesta de `GET /aut/vehiculos/configuraciones`: agrega `sinMotor` y `atributos: [ { clave, nombre, valor } ]`; nuevo filtro `atributo=clave:valor` (repetible).

**8.3 Catálogo de atributos (tablas nuevas de AUT, alcance «P o E» como el resto):**
- `aut_atributo` (`clave`, `nombre`, `tipo_valor`: `lista` o `entero`, `activo`).
- `aut_atributo_valor` (`atributo_id`, `clave`, `nombre`, `activo`) para los de tipo lista.
- `aut_configuracion_atributo` (`configuracion_id`, `atributo_id`, `valor_id` o `valor_entero`); única (configuracion, atributo).
- Sin semilla. Paquete de versiones: secciones nuevas `atributos`, `valoresAtributo` y columna o sección de atributos por configuración (forma exacta según T-1). Taxonomía acumulativa, no versionada, como hoy (SPEC-AUT-001 §5.1 duda 2).

**8.4 `aut_aplicacion` y catálogo de posiciones:**
- Tabla nueva `aut_posicion` (`dimension`: `posicion` o `lado`, `clave`, `nombre`, `activo`), con los valores de arranque de DEC-130 como únicas filas sembradas (son del expediente, no inventados). `aut_aplicacion.posicion`/`lado` siguen como texto (varchar 30) y se validan contra el catálogo activo; no cambia la llave única.
- Ruta de lectura `GET /aut/posiciones` (`cat.producto.consultar`) para que la pantalla no tenga la lista fija.

**8.5 Búsqueda y navegación:**
- Navegación: marca → modelo → año → (motor, si la configuración no es «sin motor» y el tipo de parte lo pide) → atributos opcionales. Ningún atributo es obligatorio para navegar mientras P-09 no diga otra cosa.
- `/aut/busqueda` y «partes por vehículo» no cambian de forma: siguen recibiendo `configuracionId`; los atributos solo ayudan a elegirla. El orden de resultados no cambia.
- `ICompatibilidad.DescribirConfiguracion` y el texto de la cotización (SPEC-AUT-001 «vehículo de la búsqueda») agregan los atributos al final, recortado a 200 caracteres; «sin motor» se escribe como tal y no como «sin motor registrado».
- Rendimiento: índice `(atributo_id, valor_id, configuracion_id)`; la prueba de volumen existente se amplía con atributos (cifra a fijar en la ficha, sin datos reales).

**8.6 Permisos:** ninguno nuevo. Atributos, valores y posiciones entran por paquete (`aut.catalogo.importar`), como los sinónimos en E1; tipos de unidad e identificador interno, con `ter.unidad.administrar`. Bitácora y evento: `aut.version.activada` cubre lo que llega por paquete; TER publica `ter.unidad.creada`/`.actualizada` como hoy.

## 9. Decisiones técnicas para el coordinador (no de negocio)

| Nº | Duda | Recomendación |
|---|---|---|
| T-1 | ¿Los atributos forman parte de la llave natural de la configuración? Si sí, dos configuraciones del mismo modelo, año y motor pueden coexistir (CP-AUT-56) y la llave cambia | Sí, mediante una huella de atributos (columna generada o calculada al cargar) en la única de `aut_configuracion`; si P-09 dice «solo filtro», no hace falta |
| T-2 | ¿`sin_motor` entra a la llave? | No: una configuración sin motor no puede tener motor, así que no choca con una de motor capturado del mismo modelo y año |
| T-3 | ¿Columnas fijas (`numero_ejes`, `tipo_suspension`) o catálogo genérico? | Catálogo genérico (§8.3): la ficha lo pide parametrizable y los datos del cliente no están |
| T-4 | ¿El identificador interno lo genera TER? | Sí, en TER y neutral; AUT no lo conoce |

## 10. Preguntas cerradas para Ortega (las responde con el representante del cliente)

Cada una se contesta marcando una opción o llenando el dato. Mientras no haya respuesta, se programa como parámetro vacío o con la recomendación.

| Nº | Pregunta | Opciones | Recomendación |
|---|---|---|---|
| P-01 | ¿Qué tipos de unidad atiende hoy el cliente? | Marcar: automóvil · camioneta · tractocamión · remolque o semirremolque · maquinaria · otro: ___ | Ninguna: es dato del cliente (FR-AUT-012, `analisis-taller.md` §9.1) |
| P-02 | ¿El representante del cliente puede dar **10 ejemplos reales** de vehículos que atiende, cada uno con: tipo, marca, modelo, año, motor (o «no tiene»), número de ejes, tipo de suspensión, una pieza que vende para él y su número de parte? | Sí, antes de: ___ (fecha) · No | Sí; sin ellos no se cierran P-03 a P-05 ni la prueba con datos reales (DEC-127 punto 6) |
| P-03 | Además de marca, modelo, año y motor, ¿qué dato hace que cambie la pieza (sobre todo el muelle)? | Marcar los que apliquen: número de ejes · tipo de suspensión · capacidad de carga · posición del eje · ninguno · otro: ___ | Lo que salga de los 10 ejemplos; ninguno se da por bueno antes |
| P-04 | ¿Qué piezas cambian según el motor? | Lista de tipos de pieza, cada uno Sí / No | Mientras no se diga, todas «sí» (opción conservadora ya vigente, SPEC-AUT-001 duda 9) |
| P-05 | Los remolques y semirremolques, ¿se identifican por marca, modelo y año? ¿Hay otros tipos sin motor? | Sí / No; lista de tipos sin motor: ___ | Sí, con «sin motor» (BR-AUT-014) |
| P-06 | La maquinaria, ¿se identifica por marca, modelo y año, y se mide en horas? | Sí / No / Otra forma: ___ | Ninguna: dato del cliente |
| P-07 | ¿Quién decide si una unidad se mide en kilómetros u horas? | A: siempre el tipo · B: el tipo por omisión y la unidad puede cambiarlo | B (resuelve SPEC-TER-001 duda 10 sin bloquear casos raros) |
| P-08 | Unidad sin placa ni serie: ¿qué identificador lleva? | A: consecutivo automático · B: lo escribe el asesor (por ejemplo, el número que el cliente da a su unidad) · C: lo escribe el asesor y, si lo deja vacío, automático | C |
| P-09 | Los datos extra de P-03, ¿son para distinguir vehículos (dos vehículos iguales salvo ese dato llevan piezas distintas) o solo para filtrar la lista? | A: distinguir · B: solo filtrar | Según los 10 ejemplos; si hay dos casos iguales salvo el dato, A |
| P-10 | En la aplicación de una pieza, ¿basta «delantera / trasera» y «izquierdo / derecho / ambos», o hace falta indicar el eje? | A: basta · B: por número de eje · C: por función del eje · otro: ___ (con la lista de valores) | Según los 10 ejemplos; los valores los dicta el cliente |
| P-11 | ¿Cómo les dicen en el mostrador a las piezas? | Lista de términos dictada por el cliente | La semilla queda vacía hasta que la dicte (SPEC-AUT-001 duda de negocio 7) |
| P-12 | Una lectura de kilómetros u horas menor que la anterior (cambio de tablero o error), ¿qué pide? | A: solo nota · B: nota y autorización de un supervisor | A, con bitácora (BR-AUT-011) |

**Ya resuelta, no se vuelve a preguntar:** placa y número de serie no son obligatorios (DEC-127 punto 5). **Sigue aparte:** marcas cuyos ceros no cuentan (SPEC-AUT-001 §12.2).

## 11. Al aprobar

1. Registrar la DEC en `EXP/00-governance/registro-decisiones.md` con las respuestas de §10 y las decisiones T-1 a T-4.
2. Agregar BR-AUT-010 a 015 a `EXP/02-requirements/reglas-negocio.md`; US-AUT-006a a c a `historias-usuario.md`; CP-AUT-54 a 58 a `casos-prueba.md`; FR-AUT-012 pasa de PENDIENTE a CONFIRMADO solo con P-01 a P-03 respondidas.
3. Aplicar §3, §5 y §8 a SPEC-AUT-001 como sección «Enmienda E2: unidades pesadas» y la parte de TER a SPEC-TER-001 §5.1.
4. Escribir las fichas de construcción: TER (identificador interno y lectura), AUT servidor (atributos, sin motor, posiciones, paquete) y pantallas, con reservas disjuntas.
