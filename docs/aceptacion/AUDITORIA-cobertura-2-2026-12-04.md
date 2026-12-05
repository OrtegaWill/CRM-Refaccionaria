# Auditoría de lectura: lo que IT-238 dejó sin revisar (IT-254)

- **Fecha:** 2026-12-04, sobre `9b52876e`. Revisión estática: no se compiló, no se ejecutó nada y no hubo contenedores. Los escenarios salen de la lectura y no están reproducidos.
- **Alcance:** la lista «Lo que sigue sin revisar» de `AUDITORIA-cobertura-2026-12-04.md`. Lo que quedó fuera se dice al final.
- Los hallazgos de auditorías anteriores no se repiten.
- Rutas: `M/` = `refaccionarias-platform/src/backend/Modulos/`; `I/` = `refaccionarias-platform/instalador/`.
- «Programable sí» significa que no necesita decisión de negocio ni enmienda de especificación.

## Resumen

| Id | Gravedad | Área | Programable sin decisión |
|---|---|---|---|
| AU-2 | Media | Automotriz: cargar una versión cambia lo visible y descartarla no lo deshace | No |
| IN-6 | Media | Instalador: la vuelta atrás de una actualización fallida no conserva la base actual | Sí |
| RC-1 | Media (solo con `noVendible`) | Compras: lo dañado entra a inventario sin tope ni autorización | No |
| IN-7 | Baja | Instalador: reinstalar tras desinstalar migra sin respaldo previo | Sí; confirmar en el plan |
| IN-8 | Baja | Instalador: borrar todo no comprueba que la carpeta sea una instalación | Sí |
| RP-1 | Baja | Reportes: una falla al depurar borra el archivo recién terminado | Sí |
| CO-6 | Baja | Compras: identificador de línea repetido en recepción y devolución | Sí |
| FI-5 | Observación | Finanzas: historial del tercero de toda la empresa | No |

No se vieron fugas entre empresas en lo leído.

## Automotriz

### AU-2. Cargar una versión cambia datos visibles antes de activarla, y descartarla no los revierte (Media)
- **Dónde:** `M/Automotriz/Automotriz.Aplicacion/CargaDePaquete.cs:619-683` (vínculos, números alternos y sinónimos: crear, reactivar y cambiar `tipo_opcion`), `:699-716` (marca y modelo), `:754-772` (tipo de parte, incluido `depende_de_motor` y el padre), `:791-795` (descripción de la parte). `DeshacerAsync` (`:936-950`) solo revierte aplicaciones y referencias cruzadas.
- **Escenario:** se carga un paquete que trae un vínculo nuevo entre un concepto y una parte que ya tiene aplicaciones activas. El concepto aparece como compatible desde la carga, sin activar. Si la versión se descarta, el vínculo sigue activo. Igual con un vínculo que alguien había desactivado (se reactiva) o con un tipo de parte que pasa a no depender del motor (BR-AUT-002). Una descripción vacía en el paquete borra además la que tenía la parte.
- **Contradicción:** SPEC-AUT-001 dice que al descartar «lo cargado queda inactivo e ignorado»; DEC-123 punto 1 dice que solo se versionan aplicaciones y referencias cruzadas.
- **Decisión que falta:** si lo no versionado se aplica al activar, se revierte al descartar o se acepta como está (y entonces se enmienda la especificación y se avisa en pantalla). También si un campo vacío del paquete borra el valor.
- **Programable sin decisión:** no.

El resto de la validación del paquete y de `Versiones.cs` (cerrojo, estados, ciclo de sustitución al cargar y al activar, empresa de la sesión, permiso en las rutas): sin otros hallazgos.

## Compras

### RC-1. La cantidad dañada no tiene tope (Media, solo con `com.danados_destino = noVendible`)
- **Dónde:** `M/Compras/Compras.Aplicacion/Recepciones.cs:98-103` (solo se exige no negativa), `:175-183` (el exceso y la autorización miran solo lo recibido en buen estado), `:214-217` (lo dañado genera `entrada_compra` al costo de la línea).
- **Escenario:** compra de 10 piezas. Una recepción con `cantidadRecibida: 0` y `cantidadDanada: 1000` se acepta sin autorización y puede repetirse, porque lo dañado no reduce lo pendiente. Entran 1000 piezas a la existencia y al costo promedio de la sucursal, y quedan disponibles para devolver con saldo a favor informativo.
- **Alcance:** con el valor por omisión (`soloDiferencia`) no se mueve inventario. SPEC-COM-001 no pone tope a lo dañado (dudas N2 y T3).
- **Decisión que falta:** tope de lo dañado contra lo comprado y si pasarse exige autorización (BR-CORE-004).
- **Programable sin decisión:** no.

### CO-6. Un identificador de línea ya usado en recepción o devolución no tiene error de negocio (Baja)
- **Dónde:** `Recepciones.cs:261-268`; `Devoluciones.cs:228-233`. Es lo que CO-3 dejó sin comprobar. Dentro del mismo cuerpo sí se rechaza; contra otro documento, no.
- **Qué pasa:** la inserción choca con la llave y la operación se revierte como falla no controlada (no se pierden datos).
- **Corrección:** traducirlo a 409 o 422 junto con CO-3.
- **Programable sin decisión:** sí; confirmar el código del contrato.

`Recepciones.cs` y `Devoluciones.cs`, por lo demás: sin hallazgos (compra bloqueada antes de decidir, topes de devolución, autorización ligada a la huella de lo excedido, empresa y sucursal de la sesión, costo oculto sin permiso).

## Reportes

### RP-1. Una falla posterior al «lista» borra el archivo recién generado (Baja)
- **Dónde:** `M/Reportes/Reportes.Aplicacion/ProcesarExportaciones.cs:101-123`.
- **Escenario:** `TerminarAsync` confirma la exportación como `lista`. Al caducar las que sobran (`:108-111`) falla el disco o la base. El `catch` borra `guardado`, que es el archivo ya publicado; el reintento no cambia nada porque el estado ya no es `procesando`. La persona ve «lista» y la descarga responde caducada.
- **Corrección:** dejar de considerar `guardado` como sobrante en cuanto se confirma, y aislar la depuración en su propio manejo de errores. Prueba que falle en la depuración.
- **Programable sin decisión:** sí.

Armado y descarga de archivos, por lo demás: sin hallazgos (permiso, alcance, módulo y costo vigentes al generar y al descargar; solo quien pidió; celdas de texto sin fórmulas; tope de filas con alcance de empresa).

## Instalador

### IN-6. La vuelta atrás de una actualización fallida pierde lo capturado durante la verificación (Media)
- **Dónde:** `I/linux/instalar.sh:630-634` (`volver_a_la_previa`) y `:791-810`; `I/windows/instalar.ps1:655-663` y `:825-852`.
- **Escenario:** la actualización migra y arranca el servicio; luego falla la verificación (por ejemplo, un nombre de `--direccion` que el certificado no cubre, o la salud tarda). Entre el arranque y la restauración las PC pueden vender. Se restaura el respaldo previo encima y eso desaparece sin copia. El modo `recuperar` sí la conserva antes (`conservar_base_actual`, IT-155); el fallo directo no.
- **Corrección:** conservar la base actual antes de restaurar también en este camino, e informar la ruta.
- **Programable sin decisión:** sí (aditivo; no cambia cuándo se vuelve atrás).

### IN-7. Reinstalar una versión nueva tras desinstalar migra los datos sin respaldo (Baja)
- **Dónde:** `I/linux/instalar.sh:145` y `:759-776`; `I/windows/instalar.ps1:798-812`. `desinstalar` borra `VERSION` y conserva la base.
- **Escenario:** desinstalar e instalar un paquete más nuevo sobre la misma carpeta entra como instalación `nueva`: aplica migraciones sobre datos reales sin el respaldo previo ni la vuelta atrás de `actualizar`.
- **Corrección:** si la base elegida ya tiene datos de esta sucursal, volcarla antes de migrar.
- **Programable sin decisión:** sí; confirmarlo en el plan (SPEC-INS-001 no lo pide).

### IN-8. `--borrar-todo` acepta cualquier carpeta absoluta (Baja)
- **Dónde:** `I/linux/desinstalar.sh:16` y `:24`; `I/windows/desinstalar.ps1:17` y `:38`.
- **Escenario:** una `--carpeta` mal escrita (`/opt` en vez de `/opt/plataforma`), con las dos confirmaciones, borra el árbol completo. En Windows además cierra los procesos que corran desde ella.
- **Corrección:** exigir las señales de una instalación (`configuracion/parametros-instalacion.env` o `secretos/`) antes de borrar.
- **Programable sin decisión:** sí.

IN-5 (guion bajo en permisos) alcanza también `devolver_cuenta_unica` de `instalar.sh` e `instalar.ps1:630`; conviene corregirlo en la misma pasada.

`respaldo.sh`, `respaldo.ps1`, `confiar-pc.sh` y `confiar-pc.ps1`: sin hallazgos (clave fuera del respaldo, temporales protegidos y limpiados, verificación antes de conservar; en las PC solo se instala el certificado leído, que debe ser autoridad).

## Contratos entre módulos

Leídas las implementaciones de los contratos de CAT y TER, de las consultas de CORE para módulos y de seguimiento, de `IArchivosVinculados`, de las fuentes de búsqueda de AUT y de las secciones de historial del tercero: filtran la empresa recibida y, donde corresponde, la sucursal de la sesión. `IUsuarios.ObtenerAsync` resuelve nombres solo por identificador; los usos vistos parten de filas propias. `ICompatibilidad` no tiene implementación. De POS (`Caja.Contratos`) y FIS (`Fiscal.Contratos`) no hay más contratos de consulta que los de reportes, vistos en IT-198, y las declaraciones.

### FI-5. El historial del tercero en Finanzas muestra documentos de todas las sucursales (Observación)
- **Dónde:** `M/Finanzas/Finanzas.Aplicacion/Consultas.cs:255-263`. Las demás secciones filtran la sucursal de la sesión.
- **Qué pasa:** el permiso se evalúa en la sucursal de la sesión. Puede ser intencional si la cartera es de la empresa. Mismo asunto que H5 y CO-5; efecto desde V1.
- **Programable sin decisión:** no.

## Bitácora automática de SYN

Sin hallazgos: toda escritura exige la transacción de la operación, la bitácora se escribe dentro de ella y la única actualización directa del dispositivo es la actividad, que está excluida a propósito.

## Lo que sigue sin revisar

- Contratos de CORE distintos de los citados (autorizaciones, parámetros, permisos, sucursales, comprobante, formas de pago, efectivo, operación fechada, dispositivos) e `IIdentificadoresGenericos`; la comprobación de `PermisoRequerido` en TER para el historial.
- `CargaEnSegundoPlano.cs` y `PaqueteDeCatalogo.cs` (lector del archivo, límites de descompresión).
- Rendimiento de REP con volumen: no se puede juzgar sin ejecutar.
- `escritores` de PDF y hoja, solo por muestreo.
- Instalador: `instalar.ps1` completo (se revisó su flujo de instalación y actualización por búsqueda), `lib/` salvo lo citado, y `restaurar` (ya sin hallazgos en IT-238). Nada se ejecutó.
