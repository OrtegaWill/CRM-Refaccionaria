# Plan técnico de C2: lecturas históricas con el módulo apagado

- **Estado:** plan de IT-249 sobre la lista aprobada por DEC-212 (N-13 A, con P1 a P9). El coordinador lo usa para abrir las fichas; cada ficha sigue necesitando su aprobación de plan (DEC-032).
- **Entrada:** `docs/borradores/rutas-lectura-modulo-apagado.md` (84 rutas «Sí», 58 «No»; CORE y SYN no cambian); ficha C2 de `docs/borradores/fichas-dec204.md`; SPEC-CORE-002 (enmienda D-12, DEC-204 y DEC-207); `02-requirements/permisos.md` §1; BR-CORE-008; `04-architecture/arquitectura-modular.md` §6.
- **Fuera:** pantallas (H6). La aprobación de N-13 no aprueba cambios de pantallas; su inventario es una parte aparte con su propia aprobación. Tampoco enciende `fis`.
- **Clasificación (DEC-104): compleja** (seguridad, contrato del canal, todos los módulos). Integración .NET obligatoria; revisor y segunda revisión de seguridad (DEC-170).

`BE/` es `refaccionarias-platform/src/backend/`; `INT/` es `BE/Pruebas/Integracion/`.

## 1. Mecanismo

1. **Marca por ruta.** `BE/Compartido/Modulos/AccesoPorRuta.cs` agrega un metadato nuevo (nombre de trabajo `MetadatoLecturaHistorica`) y su extensión (`.LecturaHistorica()`), junto a `ConPermiso` y `ConSesion`. No sustituye al acceso: la ruta sigue declarando `ConPermiso` o `ConSesion`.
2. **Canal, paso 5.** `BE/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs`: con el módulo apagado, pasa solo si el método es `GET` **y** la ruta lleva la marca. Todo lo demás sigue en 403 `core.modulo.deshabilitado`. Los pasos 1 a 4 y 6 (dispositivo, sesión, contraseña, tipo de PC) y después permiso, límite y aislamiento no cambian (regla 4 de la lista).
3. **Arranque.** `BE/Anfitrion.Sucursal/Arranque/VerificadorArranque.cs` rechaza la marca en una ruta que no sea `GET` (H5) y en rutas de CORE y SYN (no hace falta: son obligatorios). El servidor no arranca con una marca mal puesta.
4. **Cerrado por omisión (P1).** Una ruta nueva nace sin marca y, por tanto, negada.
5. **Permisos (P2, H1).** Se lee con el permiso que ya declara la ruta, aunque también sirva para escribir. No se crean permisos. Las escrituras siguen negadas por el canal. Si algún día la evaluación de permisos filtra por módulo, debe respetar la marca; una prueba lo fija (§4).
6. **Reimpresión (P3, H2).** `/cotizaciones/{id}/pdf` y `/comprobantes/{documentoId}` de POS se marcan; la copia sigue escribiendo su bitácora como hoy. No se cambia `Comprobantes.cs`.
7. **REP (P9, H3).** Sin cambios: sus rutas no se marcan y la negación propia de REP con el módulo de origen apagado se conserva.
8. **AUT (P8).** Ninguna ruta se marca.
9. **Migraciones:** ninguna. **Eventos:** ninguno. **Contratos entre módulos:** ninguno.

## 2. Enmiendas propuestas (se escriben en C2-a, la iteración que programa; DEC-212)

**SPEC-CORE-002, sección «Lectura histórica de un módulo deshabilitado (D-12)»**, sustituir el último punto por:

> - Con el módulo deshabilitado, el canal deja pasar solo las rutas `GET` marcadas como lectura histórica; las demás responden 403 `core.modulo.deshabilitado`. La lista aprobada está en `docs/borradores/rutas-lectura-modulo-apagado.md` (DEC-212, N-13, con P1 a P9). Una ruta nueva nace sin marca. La marca solo salta la comprobación del módulo: dispositivo, sesión, tipo de PC, permiso, límite y aislamiento siguen igual. El servidor no arranca si la marca está en una ruta que no sea `GET`.

Y en el renglón del canal (hoy «**Pendiente de construir:** desde IT-011 el canal niega también las lecturas»): quitar la nota cuando se integre C2-d.

**`02-requirements/permisos.md` §1**, precisar la frase de los permisos de escritura (P2):

> Con el módulo deshabilitado, sus permisos dejan de autorizar escrituras. Las rutas de lectura histórica aprobadas (DEC-212) siguen pidiendo el permiso que declaran, aunque ese permiso también sirva para escribir.

La frase exacta se ajusta al texto vigente de `permisos.md` al construir, sin cambiar su sentido.

## 3. Iteraciones

Cada una marca sus rutas y trae su propia prueba, con la lista aprobada del módulo escrita como literal en la prueba (L4). Ninguna comparte archivos con otra. Se encadenan: C2-a primero; C2-b, C2-c y C2-d pueden ir en paralelo entre sí cuando C2-a esté en main, si sus módulos están libres en `docs/estado.md`.

| Iteración | Alcance | Rutas «Sí» | Crear | Modificar | Espera |
|---|---|---|---|---|---|
| **C2-a** | Marca, canal, arranque, enmiendas y VEN | 9 | `INT/Core/LecturaHistoricaPruebas.cs`; `INT/Ventas/LecturaHistoricaVentasPruebas.cs` | `BE/Compartido/Modulos/AccesoPorRuta.cs`; `BE/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs`; `BE/Anfitrion.Sucursal/Arranque/VerificadorArranque.cs`; `RutasDeAnticipos.cs`, `RutasDeCorrecciones.cs`, `RutasDeCotizaciones.cs`, `RutasDeVentas.cs` de `Ventas.Api`; `INT/Core/CanalDePeticionesPruebas.cs`, `INT/Core/ModuloDeCanalPrueba.cs`; `INT/Transversales/ModulosApagados.cs`, `ModulosPruebas.cs`, `PlataformaSinExtensionesPruebas.cs`; SPEC-CORE-002; `permisos.md` | `Modulos/Ventas` libre |
| **C2-b** | POS, FIN y CRM | 5 + 7 + 5 = 17 | `INT/Caja/LecturaHistoricaCajaPruebas.cs`; `INT/Finanzas/LecturaHistoricaFinanzasPruebas.cs`; `INT/Crm/LecturaHistoricaCrmPruebas.cs` | `Rutas*.cs` de `Caja.Api`, `Finanzas.Api` y `Crm.Api` (solo los que tienen rutas «Sí»); `INT/Crm/TareasPruebas.cs` si espera 403 en una lectura marcada | C2-a en main; `Modulos/Caja`, `Modulos/Finanzas`, `Modulos/Crm` libres |
| **C2-c** | INV y COM | 15 + 9 = 24 | `INT/Inventarios/LecturaHistoricaInventariosPruebas.cs`; `INT/Compras/LecturaHistoricaComprasPruebas.cs` | `Rutas*.cs` de `Inventarios.Api` y `Compras.Api` con rutas «Sí» | C2-a en main; IT-247 (`Modulos/Inventarios`) e IT-241 (`Modulos/Compras`) integradas |
| **C2-d** | FIS, TER y CAT; quitar la nota «pendiente» | 6 + 11 + 17 = 34 | `INT/Fiscal/LecturaHistoricaFiscalPruebas.cs`; `INT/Terceros/LecturaHistoricaTercerosPruebas.cs`; `INT/Catalogo/LecturaHistoricaCatalogoPruebas.cs` | `RutasDeFiscal.cs`; `Rutas*.cs` de `Terceros.Api` y `Catalogo.Api` con rutas «Sí»; `INT/Fiscal/AislamientoPruebas.cs`; SPEC-CORE-002 (solo la nota) | C2-a en main; IT-248 (`Modulos/Catalogo`) integrada |
| **C2-e** | Pantallas (H6) | — | Inventario de pantallas y su propuesta | — | C2-d integrada; **requiere aprobación nueva** del dueño |

Total marcado: 9 + 17 + 24 + 34 = 84, igual a la lista. AUT y REP: 0.

Notas para las fichas:
- Las carpetas `INT/<Módulo>/` ya existen (árbol del 2026-12-04); cada parte solo crea su archivo.
- C2-a revisa además `INT/Reportes/*`: deben seguir esperando `core.modulo.deshabilitado` (REP no se marca). Si alguna falla, se reporta; no se cambia REP.
- P5: `/cajas` queda negada. Si la consulta de turnos necesitara el nombre de la caja con POS apagado, C2-b no marca `/cajas`: se regresa al coordinador para aprobación nueva.
- Con CAT o TER apagados casi toda la operación está apagada (dependencias declaradas). La prueba apaga primero lo que los requiere.

## 4. Pruebas (por iteración, integración .NET)

1. Por cada ruta «Sí» del módulo, con el módulo **apagado de verdad** (H4, `IntegracionOpcional`): 200 con permiso; 403 sin permiso; datos de otra empresa o sucursal no aparecen.
2. Por cada ruta «No» del módulo, apagado: 403 `core.modulo.deshabilitado`.
3. Una escritura del módulo, apagado: 403 `core.modulo.deshabilitado`, aunque la ruta comparta permiso con una lectura marcada (H1).
4. Lista marcada igual a la aprobada: la prueba enumera las rutas del módulo con la marca y las compara con su literal (ni una más, ni una menos).
5. Solo C2-a: el arranque falla con la marca en `POST`, `PUT`, `PATCH` o `DELETE`; una ruta `GET` sin marca se niega; el tipo de PC que no admite el módulo sigue en 403 aunque la ruta esté marcada; AUT y REP tienen 0 rutas marcadas.
6. Solo C2-b: la reimpresión de comprobante con `copia=true` y POS apagado deja su registro en bitácora (H2).

## 5. Mutaciones que deben morir (DEC-110)

1. El canal deja pasar cualquier método con la marca.
2. El canal deja pasar todo `GET` del módulo apagado, marcado o no.
3. La lectura marcada salta el permiso.
4. La lectura marcada salta el tipo de PC.
5. La lectura marcada salta el aislamiento por empresa o sucursal.
6. El arranque acepta la marca en una escritura.
7. Una ruta «No» de la lista recibe la marca (lo mata la prueba 4).
8. La reimpresión deja de escribir su bitácora.

## 6. Riesgos

- C2-a toca el canal y el arranque, que son compartidos por naturaleza: un solo programador a la vez, sin otra iteración en `Anfitrion.Sucursal/` mientras dure.
- Los números de línea de la lista son del 2026-12-04; la ficha se guía por método y patrón, no por línea.
