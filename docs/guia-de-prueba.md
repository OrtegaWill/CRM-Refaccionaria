# Guía de prueba: un día completo en la tienda

Para quien va a probar el sistema en una PC con Windows, con **datos inventados**. Sirve después como base para capacitar al personal: cada paso dice quién lo hace, dónde entra, qué escribe, qué debe ver y qué hacer si no sale.

Se escribió leyendo lo que la aplicación hace de verdad (pantallas, mensajes y los guiones de recorrido que ya se probaron con un navegador). Al día con `main` el 2026-12-04, con los pull requests 103 y 104; lo agregado ese día se leyó en el código y **no se recorrió en pantalla**. Las secciones 9 (taller) y 10 (portal central) se agregaron el 2026-12-14 leyendo `main` en `e5d00363`; **tampoco se recorrieron en pantalla**. Lo que aún no está integrado va aparte (sección 8). Si algo de esta guía no coincide con lo que ve en pantalla, **anótelo** (sección 7): es justo lo que se busca.

> **Todo lo de esta guía es ficticio.** No escriba nombres, precios, teléfonos ni contraseñas reales. Esta guía vive en un repositorio público.

**Qué no cubre.** Los reportes sí están en el menú (sección **Reportes**, paso 11). El seguimiento de clientes (CRM) está encendido: aparece como **Seguimiento** en el menú (sección 6). La facturación no entra en esta prueba (sección 6). El taller y el portal central se prueban aparte (secciones 9 y 10).

---

## 1. Antes de empezar

**Qué se instala.** Un servidor de sucursal (el programa, su base de datos MySQL y la aplicación web) que queda funcionando como servicio de Windows. Se usa desde el navegador (Edge o Chrome) en `https://localhost`.

**Qué se necesita.**

- Una PC con Windows 10 u 11 de 64 bits, cuenta de administrador e internet (solo para instalar).
- Haber seguido la [guía de instalación en Windows](guia-instalacion-windows.md) hasta entrar con el usuario `admin` y cambiar su contraseña. Esa guía instala la PC con tipo «administracion», que abre **todas** las pantallas: es lo que esta prueba necesita, porque todo el equipo trabajará desde la misma PC, uno después de otro.
- Una hoja de papel (o un bloc de notas) para anotar usuarios, contraseñas de prueba y folios.
- El Bloc de notas de Windows (para crear dos archivos de texto pequeños en la sección 2).

**Quiénes participan.** Una sola persona puede hacer todos los papeles, cerrando sesión y entrando con el siguiente usuario. Los papeles son:

| Papel | Usuario de ejemplo | Rol de origen que se copia |
|---|---|---|
| Administrador | `admin` (ya existe) | Administrador de empresa |
| Gerente | `gerente1` | Gerente de sucursal |
| Cajero | `cajero1` | Cajero |
| Vendedor | `vendedor1` | Vendedor |
| Almacenista | `almacen1` | Almacenista |
| Comprador | `comprador1` | Comprador |

**Cómo cambiar de persona.** Botón **Cerrar sesión** (arriba a la derecha) y se entra con el otro usuario. La PC no se vuelve a activar: ya quedó activada en la instalación.

**Reglas de la pantalla que conviene saber.**

- Los importes se escriben **con punto decimal** y dos decimales como máximo: `116.00`, no `116,00`.
- Los paneles y ventanas se cierran con **Esc**.
- Lo que sale de la política del usuario (un descuento, recibir de más, cancelar, devolver, un corte con diferencia) pide la **autorización de otra persona**. En la ventana «Se necesita autorización» esa persona escribe su acceso y su contraseña en la misma terminal (bloque «Autorizar aquí»); la sesión de quien pidió no se cierra.

---

## 2. Preparar la tienda de prueba

Lo hace el **Administrador** (`admin`), en este orden. Cada punto depende del anterior.

### 2.1 Usuarios y roles

Los roles de origen (Cajero, Vendedor, etc.) **no se editan**: se **copia** el rol y se asigna la copia.

**Para cada papel de la tabla de la sección 1 (excepto Administrador):**

1. **Administración → Roles.** En la lista, el rol de origen (por ejemplo «Cajero») tiene el botón **Ver**. Púlselo.
2. En el panel que se abre, baje a **Copiar este rol**. En **Nombre de la copia** escriba, por ejemplo, `Cajero de prueba` y pulse **Crear copia**. Debe ver el aviso «Rol «Cajero de prueba» creado».
3. **Administración → Usuarios → Nuevo usuario** (atajo **Alt N**). Capture **Nombre** (`Cajero de Prueba`) y **Nombre de acceso** (`cajero1`). Pulse **Crear usuario**.
4. Aparece «Contraseña temporal de cajero1». Es **la única vez que se muestra**: pulse **Copiar** o anótela, y luego **Listo**.
5. En la lista de usuarios abra al usuario nuevo (botón **Abrir a …**). En **Asignaciones de rol** elija en **Rol** la copia (`Cajero de prueba`), en **Alcance de la asignación** elija **Toda la empresa** y pulse **Agregar asignación**.
6. Primer acceso de cada usuario: al entrar con la contraseña temporal, la aplicación pide «Cambia tu contraseña». La nueva lleva **de 4 a 8 caracteres**, sin el nombre de acceso y que no sea una contraseña común. Ejemplo de prueba: `Tienda26`. Si la rechaza, pruebe otra. Anótela.

**Debe ver al terminar:** los cinco usuarios en la lista, cada uno con una asignación a «Toda la empresa».

**Si no sale.**
- «No tienes permiso…»: está entrando con otro usuario; vuelva a `admin`.
- No aparece la copia en el selector **Rol**: cierre el panel y vuelva a abrir al usuario.
- Perdió la contraseña temporal: en el usuario, pulse **Restablecer contraseña** (genera otra).

### 2.2 Almacén

**Existencias → Almacenes → Nuevo almacén.**

| Campo | Capture |
|---|---|
| Clave | `PRINCIPAL` |
| Nombre | `Almacén principal` |
| Tipo | `Vendible` |

Pulse **Crear almacén**. **Debe ver** el almacén en la lista, estado activo.

### 2.3 Formas de pago

**No hay que crearlas**: la instalación trae tres formas de prueba, que son las que se usan en esta guía:

- `Efectivo (valor de prueba)`
- `Tarjeta (valor de prueba)` (pide el folio de aprobación de la terminal)
- `Transferencia (valor de prueba)`

Para verlas: **Administración → Catálogos**, catálogo **Formas de pago**. Ahí mismo, con **Nuevo elemento**, se crean otras: se elige el **Tipo de forma de pago** (efectivo, electrónico u otro) y se marca si **pide el folio de aprobación de la terminal**. Una forma que ya se usó conserva sus restricciones. **No cree una segunda forma de tipo efectivo:** el fondo de caja se espera en una sola (la primera por clave) y el corte no cuadraría como en esta guía.

### 2.4 Cajas, motivos y parámetros

Antes de empezar, **Administración** avisa arriba qué falta para vender (almacén, lista de precios, formas de pago, caja), con un enlace a cada cosa. Cuando el aviso desaparece, se puede vender.

**Cajas.** **Caja → Cajas → Nueva caja.** Clave `C1`, Nombre `Caja uno`; deje vacío «PC asignada». **Guardar**.

**Motivos.** **Administración → Catálogos →** catálogo **Motivos →** **Nuevo elemento.** El **Tipo de motivo** se elige de una lista con nombres (ojo: «Devolución de venta» y «Devolución a proveedor» son distintos):

| Clave | Descripción | Tipo de motivo |
|---|---|---|
| `CAN` | `Error de captura` | Cancelación de venta |
| `DEV` | `Pieza no necesaria` | Devolución de venta |

**Parámetros.** **Administración → Parámetros.** La lista es larga: en **Módulo** elija **VEN** y quedan solo los de ventas. También puede escribir en **Buscar por nombre o código**. Abra el parámetro, elija o escriba el valor en la línea del nivel que corresponda y pulse **Guardar en …**:

| Parámetro | Valor | Nivel |
|---|---|---|
| `ven.cotizacion_vigencia_dias` | `15` | empresa |
| `ven.almacen_venta` | elija `Almacén principal (PRINCIPAL)` de la lista | sucursal |
| `ven.lista_precio_por_omision` | elija `Lista de mostrador (MOSTRADOR)` de la lista (se crea en 2.5) | empresa |

Los dos últimos se eligen **por nombre**: la pantalla nunca pide un identificador. Si la lista está vacía, dice qué crear y dónde. Ahora no hace falta ayuda técnica.

### 2.5 Productos y precios

Todo en **Catálogo**. Orden:

1. **Clasificaciones →** en el selector de arriba elija **Unidades de medida** **→ Nueva unidad de medida.** Clave `PZA`, Nombre `Pieza`.
2. **Impuestos → Nuevo impuesto.** Clave `IVA16`, Nombre `IVA 16 %`, Tasa (%) `16`. **Crear impuesto**.
3. **Listas de precios → Nueva lista.** Clave `MOSTRADOR`, Nombre `Lista de mostrador`, Moneda `Peso mexicano (valor de prueba)`, marque **El precio incluye impuesto**. **Crear lista**.
4. **Conceptos → Nuevo concepto** (atajo **Alt N**), uno por producto:

   | Código interno | Nombre | Costo de referencia |
   |---|---|---|
   | `BAL-001` | `Balata delantera de prueba` | `40.00` |
   | `BAL-EQ1` | `Balata equivalente de prueba` | `30.00` |
   | `FIL-001` | `Filtro de aceite de prueba` | `20.00` |

   En cada uno: **Tipo** `Producto`; **Unidad de medida** `Pieza`; deje marcado **Maneja existencias**; en **Impuestos** marque `IVA 16 % (16 %)`. **Crear concepto**.
5. **Precios → Nuevo precio**, uno por producto: **Lista de precios** `Lista de mostrador`, el producto, **Importe**:

   | Producto | Importe (con IVA) |
   |---|---|
   | `BAL-001` | `116.00` |
   | `BAL-EQ1` | `98.00` |
   | `FIL-001` | `58.00` |

   **Guardar precio**. **Debe ver** «Precio guardado: …».

Ahora sí vuelva a 2.4 y elija los dos parámetros que faltaban (almacén y lista).

### 2.6 Clientes y proveedor

**Clientes → Terceros → Nuevo tercero** (atajo **Alt N**). Elija **Alta completa**.

| | Cliente | Proveedor |
|---|---|---|
| Nombre | `Transportes Ficticios SA` | `Refacciones Ficticias SA` |
| Tipo de persona | Persona moral | Persona moral |
| Roles | marque **Cliente** | marque **Proveedor** |

Deje vacíos teléfono e identificador fiscal. **Crear tercero**.

**Línea de crédito del cliente.** **Crédito → Crédito de clientes.** En **Cliente** busque y elija `Transportes Ficticios SA`; pulse **Asignar crédito**: **Límite de crédito** `5000.00`, **Plazo en días naturales** `30`. **Asignar crédito**.
**Debe ver:** Límite $5,000.00, Plazo 30 días, Saldo $0.00, Disponible $5,000.00.

### 2.7 Existencias iniciales

**Existencias → Existencia inicial.** Se carga con un archivo `.csv` (no con un libro de Excel).

1. Abra el **Bloc de notas** y escriba exactamente estas tres líneas:

   ```
   codigo,cantidad,costo_unitario
   BAL-001,50,40.00
   BAL-EQ1,20,30.00
   ```

   **Archivo → Guardar como**, nombre `apertura.csv`, tipo «Todos los archivos», codificación **UTF-8**. (Si prefiere, la pantalla tiene el botón **Descargar plantilla**; el contenido debe quedar igual.)
2. En la pantalla: **Almacén de la existencia inicial** `Almacén principal`; elija el archivo; pulse **Simular**. Debe decir «2 filas, 2 correctas, 0 con error».
3. Pulse **Aplicar**. **Debe ver** «Existencia inicial aplicada».

Si un aviso emergente de la esquina inferior derecha tapa **Simular** o **Aplicar**, ciérrelo con su **×**.

`FIL-001` queda **sin existencia a propósito**: sirve para probar que no se vende lo que no hay.

**Archivos grandes.** Desde IT-088 la existencia inicial acepta un archivo de hasta 2 MB (más de 1 MB ya no se corta). Para esta prueba basta el de unas líneas.

**Verifique.** **Existencias → Existencias**: `BAL-001` 50, `BAL-EQ1` 20.

**Si no sale.** «El archivo no es válido. Usa la plantilla.»: revise que la primera línea sea idéntica y que no haya espacios; si Excel lo guardó con `;` en lugar de `,`, vuelva a hacerlo con el Bloc de notas.

### 2.8 Catálogo automotriz (solo para la prueba de búsqueda por vehículo)

Se carga un paquete: una carpeta comprimida (`.zip`) con nueve archivos `.csv`. El `.zip` puede pesar hasta 16 MB (desde IT-088 ya no se corta en 1 MB); el de esta prueba pesa unos kilobytes.

1. Cree una carpeta `paquete` en el Escritorio. En el Explorador, menú **Ver → Mostrar → Extensiones de nombre de archivo**, para ver y poner bien las extensiones.
2. Con el Bloc de notas cree estos nueve archivos **con el nombre exacto**, guardados en UTF-8 y dentro de `paquete`. El contenido de cada uno va entre las líneas:

**`marcas.csv`**
```
clave,nombre
MF,Marca Ficticia
```

**`modelos.csv`**
```
marca,clave,nombre
MF,M1,Modelo Uno
MF,M2,Modelo Dos
```

**`configuraciones.csv`**
```
marca,modelo,anio,motor,region
MF,M1,2020,Motor 2.0 ficticio,MX
MF,M1,2020,,MX
MF,M2,2021,Motor 3.0 ficticio,MX
```

**`tiposParte.csv`**
```
clave,nombre,nivel,padre,dependeDeMotor
FRENOS,Frenos,categoria,,false
BALATA,Balatas,tipo,FRENOS,false
FILTRO,Filtros de aceite,tipo,,true
```

**`partes.csv`**
```
numero,tipoParte,marcaParte,descripcion
BAL-100-A,BALATA,Marca Parte Ficticia,Balata delantera original ficticia
BAL 200 B,BALATA,Otra Marca Ficticia,Balata equivalente ficticia
BAL-050,BALATA,Marca Parte Ficticia,Balata anterior ficticia
FIL-300,FILTRO,Marca Parte Ficticia,Filtro de aceite ficticio
```

**`aplicaciones.csv`**
```
numeroParte,marcaParte,marca,modelo,anio,motor,region,posicion,lado,fuente,nota
BAL-100-A,Marca Parte Ficticia,MF,M1,2020,Motor 2.0 ficticio,MX,delantera,ambos,Catalogo ficticio,
BAL 200 B,Otra Marca Ficticia,MF,M1,2020,Motor 2.0 ficticio,MX,delantera,ambos,Catalogo ficticio,
FIL-300,Marca Parte Ficticia,MF,M1,2020,Motor 2.0 ficticio,MX,noAplica,noAplica,Catalogo ficticio,
```

**`referenciasCruzadas.csv`**
```
numeroOrigen,numeroDestino,tipo,fuente,nota
BAL-100-A,BAL 200 B,equivalente,Catalogo ficticio,
BAL-050,BAL-100-A,sustitucion,Catalogo ficticio,Reemplazada por la 100-A
```

**`vinculos.csv`**
```
codigoConcepto,numeroParte,tipoOpcion,marcaParte
BAL-001,BAL-100-A,original,Marca Parte Ficticia
BAL-EQ1,BAL 200 B,equivalente,Otra Marca Ficticia
FIL-001,FIL-300,original,Marca Parte Ficticia
```

**`numerosAlternos.csv`**
```
codigoConcepto,numero
BAL-001,ALT-9981-X
```

3. Dentro de `paquete`, seleccione **los nueve archivos** (Ctrl+A), clic derecho → **Comprimir en archivo ZIP** (Windows 11) o **Enviar a → Carpeta comprimida** (Windows 10). Sale un `.zip`; los archivos deben quedar **en la raíz** del zip, no dentro de otra carpeta.
4. **Catálogo → Versiones del catálogo.** Abra **Cargar una versión**, en **Paquete del catálogo** elija el `.zip`, **Número de versión** `1`, **Cargar versión**.
5. **Debe ver** «Versión 1: …» con el resumen y `0 con error`. Pulse **Activar la versión 1**, y en la ventana **Activar**. Debe ver «Versión 1 activada».

**Si no sale.** La pantalla lista los errores **por fila**: corrija el archivo y vuelva a cargarlo con el **mismo** número de versión si la carga se interrumpió, o con el siguiente (`2`) si ya quedó registrada con errores.

---

## 3. Un día completo, por rol

Orden de las operaciones (es el orden que ya se probó con el navegador). Cada paso: **Quién · Dónde · Captura · Debe ver · Si no sale.** Las cuentas están al final de esta sección; compárelas al terminar cada paso.

Existencia de `BAL-001` al empezar: **50**. Cliente: `Transportes Ficticios SA`, crédito de 5,000.00.

### Paso 1. Abrir turno

- **Quién:** Cajero (`cajero1`).
- **Dónde:** **Caja → Mi turno.**
- **Captura:** en **Caja** elija `C1 · Caja uno`; **Fondo inicial** `500.00`; pulse **Abrir turno**.
- **Debe ver:** insignia «Turno abierto», `C1 · Caja uno`, **Fondo inicial** $500.00, y «No hay movimientos en este turno».
- **Si no sale:** «Todavía no hay cajas configuradas…» → falta crear la caja (2.4). «No tienes permiso para abrir ni cerrar un turno» → no es el Cajero.

### Paso 2. Venta de contado

- **Quién:** Cajero.
- **Dónde:** **Venta** (se abre «Venta de mostrador»).
- **Captura:**
  1. **F2**, escriba `BAL-001` y **Enter**: la balata entra al **Ticket**.
  2. En **Cantidad de BAL-001** escriba `2` y **Tab**. **Total $232.00.**
  3. **F9** (Cobrar). La ventana ya trae el efectivo por el total: escriba `300` (reemplaza el número). Aparece **Cambio $68.00**.
  4. **Enter**.
- **Debe ver:** «Cobro registrado», el **Folio** (anótelo: lo llamaremos `FOLIO-A`) y **Cambio $68.00**. Pulse **Nueva venta**.
- **Si no sale:**
  - «No tienes un turno abierto. Ábrelo en Caja para poder cobrar.» → haga el paso 1.
  - «No hay almacén de venta configurado…» o «…lista de precios…» → faltan los parámetros de 2.4.
  - «No se recibió respuesta…»: se cortó la conexión. Use **Reintentar** (repite el mismo cobro, no lo duplica).

### Paso 3. Venta a crédito

- **Quién:** Cajero.
- **Dónde:** **Venta.**
- **Captura:**
  1. **F2**, `BAL-001`, **Enter**; **Cantidad** `3`, **Tab**. **Total $348.00.**
  2. Antes de elegir cliente, el botón **Vender a crédito** está apagado y el texto dice «Para vender a crédito elige un cliente (F3). Al público en general no se le da crédito.»
  3. **F3**; en **Buscar cliente** escriba `Transportes`; pulse **Elegir a Transportes Ficticios SA**.
  4. Pulse **Vender a crédito** (**Alt+C**).
- **Debe ver:** «Venta a crédito: folio …» (anótelo: `FOLIO-B`). **No** se abre el cobro: no entra dinero a la caja.
- **Si no sale:** «Este cliente no tiene crédito asignado» → falta 2.6. «El total pasa del crédito disponible…» → el total no coincide; revise la cantidad.

### Paso 4. Abonar

- **Quién:** Cajero.
- **Dónde:** **Crédito → Abonos.**
- **Captura:** **Registrar abono**; en **Cliente** busque y elija `Transportes Ficticios SA`; **Importe del abono (pesos, con punto decimal)** `100.00`; **Cobrar abono**. En la ventana de cobro el efectivo ya trae `100.00`: **Enter**. Pulse el botón final de la ventana («Listo» o «Nueva venta») y luego **Listo**.
- **Debe ver:** «Cobro registrado» y el abono registrado.
- **Verificación (Administrador):** **Crédito → Crédito de clientes**, cliente `Transportes Ficticios SA`: **Saldo $248.00** (348.00 − 100.00) y **Disponible $4,752.00**.
- **Si no sale:** el botón **Registrar abono** no aparece sin el permiso de cobrar en caja (el Cajero lo tiene).

### Paso 5. Cotizar y convertir en venta

**5a. Cotizar con descuento.**

- **Quién:** Vendedor (`vendedor1`). Autoriza el descuento el Gerente.
- **Dónde:** **Venta.**
- **Captura:**
  1. **F2**, `BAL-001`, **Enter**; **Cantidad** `4`, **Tab**. Total $464.00.
  2. **F3** y elija a `Transportes Ficticios SA` (una cotización necesita cliente).
  3. En el renglón del producto pulse **Descuento o precio**; en **Qué ajustar** deje **Descuento**; **Descuento (%)** `10`; **Aplicar**. El renglón muestra «Pide autorización» y el total baja a **$417.60**.
  4. Pulse **Guardar como cotización**.
  5. Sale «Se necesita autorización»: el **Gerente** escribe en **Acceso del autorizador** `gerente1`, su **Contraseña del autorizador** y en **Motivo (obligatorio)** `Cliente de flotilla con volumen`; pulse **Autorizar**.
- **Opcional, unidad del cliente:** si `Transportes Ficticios SA` tiene una unidad (**Clientes → Unidades**) y quien cotiza puede consultar terceros, antes de guardar aparece **Unidad del cliente (opcional)**; elíjala. Debe verse después en el detalle de la cotización. Sin unidades dice «El cliente no tiene unidades registradas.»
- **Debe ver:** «Cotización guardada: folio …» (anótelo: `FOLIO-C`) y el botón **Descargar PDF** (opcional: el PDF debe traer los 4 renglones y el total $417.60).
- **Si no sale:** si no se puede cotizar, falta `ven.cotizacion_vigencia_dias` (2.4). Si el descuento se rechaza, quien autoriza no tiene permiso o puso mal la contraseña.

**5b. Convertir una parte en venta y dejarla pendiente de cobro.**

- **Quién:** Vendedor.
- **Dónde:** **Ventas → Cotizaciones.**
- **Captura:** pulse **Ver cotización `FOLIO-C`** → **Convertir en venta** → en el aviso, **Convertir en venta** otra vez. Vuelve a **Venta** con la leyenda del origen. Cambie **Cantidad de BAL-001** a `1` y **Tab**: **Total $104.40.** Pulse **Dejar pendiente de cobro**.
- **Debe ver:** «Documento pendiente de cobro: folio …» (anótelo: `FOLIO-D`).
- **Si no sale:** este camino (Vendedor deja pendiente, Cajero cobra) no lo recorre todavía el guion automático. Si algo falla, anótelo con detalle (sección 7).

**5c. Cobrar lo pendiente.**

- **Quién:** Cajero.
- **Dónde:** **Caja → Pendientes de cobro.**
- **Captura:** en **Folio o cliente** escriba `FOLIO-D`; pulse **Cobrar `FOLIO-D`**; en la ventana escriba efectivo `200` (aparece **Cambio $95.60**); **Enter**.
- **Debe ver:** «Cobro registrado», **Cambio $95.60**.

### Paso 6. Comprar y recibir

**6a. Registrar la compra.**

- **Quién:** Comprador (`comprador1`).
- **Dónde:** **Compras → Compras → Registrar compra.**
- **Captura:** **Proveedor** busque `Refacciones` y elija `Refacciones Ficticias SA`; **Documento del proveedor (factura o remisión)** `F-2001`; **Producto** busque `BAL-001`; **Cantidad** `10`; **Costo unitario sin IVA** `47.31`; **Agregar producto**; en **Qué hacer al registrar** deje **Solo registrar la compra**; **Registrar compra**.
- **Debe ver:** la compra en la lista con **total $473.10** (10 × 47.31). Pulse **Ver compra …** para abrirla y anote su folio.
- **Si no sale:** «Para capturar una compra necesitas el permiso de consultar costos…» → no está con el Comprador.

**6b. Primera recepción: 6 buenas y 1 dañada.**

- **Quién:** Almacenista (`almacen1`). **No debe ver costos.**
- **Dónde:** **Compras → Compras → Ver compra …**
- **Captura:** pulse **Recibir**; **Cantidad recibida ahora de Balata delantera de prueba** `6`; **Cantidad dañada ahora de …** `1`; **Confirmar recepción**.
- **Debe ver:** una recepción con Recibida 6, Dañada 1, **Pendiente 4**. **Sin** columnas de costo ni importe. La existencia de `BAL-001` sube en 6 (la dañada solo se anota).

**6c. Segunda recepción: 6 más, 2 de más, con autorización del gerente.**

- **Quién:** Almacenista; autoriza el Gerente.
- **Captura:** **Recibir**; **Cantidad recibida ahora** `6`. Aparece «Excede lo comprado en 2: pedirá autorización.» Pulse **Confirmar recepción**. En «Se necesita autorización» el **Gerente** escribe `gerente1`, su contraseña y **Motivo (obligatorio)** `Llegó mercancía de más que sí se queda`; **Autorizar**.
- **Debe ver:** dos recepciones en la compra. La existencia de `BAL-001` sube otras 6.
- **Si no sale:** «La autorización ya no sirve: venció, ya se usó o es de otro valor.» → repita la recepción con los mismos 6 y pida otra autorización.

### Paso 7. Cancelar y devolver

**7a. Una venta para cancelar, pagada con tarjeta.**

- **Quién:** Cajero.
- **Dónde:** **Venta.**
- **Captura:** **F2**, `BAL-EQ1`, **Enter** (Total $98.00). **F9**. En **Efectivo** borre el importe (déjelo vacío); en **Tarjeta (valor de prueba)** escriba `98.00` y en **Folio de aprobación (Tarjeta…)** `A-1001`. **Cobrar**. Anote el folio (`FOLIO-E`).

**7b. Cancelarla.**

- **Quién:** Cajero; autoriza el Gerente.
- **Dónde:** **Ventas → Documentos.**
- **Captura:** en **Folio** escriba `FOLIO-E`; **Ver documento `FOLIO-E`** → **Cancelar la venta**. En el panel: **Motivo de la cancelación** `Error de captura`; **Referencia del reembolso con Tarjeta (valor de prueba)** `REF-001`; **Cancelar la venta**. El Gerente autoriza en la ventana (acceso, contraseña, motivo `Error de captura, se cancela`).
- **Debe ver:** «Venta cancelada», con el reembolso de **$98.00** a la tarjeta. La existencia de `BAL-EQ1` vuelve a 20.
- **Si no sale:** la cancelación solo se acepta el mismo día de la venta.

**7c. Devolver una pieza de la venta de contado.**

- **Quién:** Cajero; autoriza el Gerente.
- **Dónde:** **Ventas → Documentos.**
- **Captura:** **Folio** `FOLIO-A` → **Ver documento** → **Devolver**. **Cantidad a devolver de Balata delantera de prueba** `1`; **Destino de …** `Regresa a la venta`; **Qué se hace con el dinero** `Reembolso`; **Motivo de la devolución** `Pieza no necesaria`; **Registrar la devolución**. El Gerente autoriza (motivo `Devolución parcial autorizada`).
- **Debe ver:** «Devolución registrada» y el reembolso en efectivo de **$116.00**. La existencia de `BAL-001` sube 1.

### Paso 8. Buscar por vehículo

- **Quién:** Vendedor.
- **Dónde:** **Catálogo → Buscar partes.**
- **Captura:**
  1. Si lo pide, en **Lista de precios** elija `Lista de mostrador`.
  2. **Alt+V** (**Elegir vehículo**): **Marca** `Marca Ficticia`, **Modelo** `Modelo Uno`, **Año** `2020`, **Motor** `Motor 2.0 ficticio`.
  3. En **Buscar parte** escriba `balata`.
- **Debe ver:** el aviso «Vehículo: …», y `BAL-001` y `BAL-EQ1` con su compatibilidad. Una aplicación del catálogo que nadie ha revisado sale como **Verificar** (no como **Aplica**): es lo correcto. Pulse **Ficha** para ver sus alternativas y aplicaciones.
- **Más pruebas** (sin vehículo): `ALT 9981x` debe encontrar `BAL-001` «Por su número alterno»; `BAL200B` debe encontrar `BAL-EQ1`; `FIL-300` debe mostrar `FIL-001` sin existencia; `ZZZ-NO-EXISTE-9` debe decir «Sin resultados».
- **Si no sale:** sin catálogo activo (2.8) no hay marcas que elegir. Si elige «Sin motor registrado», **nada se presenta como compatible**: es lo correcto.

### Paso 9. Contar inventario

**9a. Contar.**

- **Quién:** Almacenista.
- **Dónde:** **Existencias → Conteos.**
- **Captura:** **Abrir conteo**; **Almacén** `Almacén principal`; **Tipo de conteo** `Completo (todo lo que tiene saldo)`; **Abrir conteo**. Abra el conteo de la lista (**Abrir conteo …**). Es un conteo **a ciegas**: no muestra la existencia esperada. Capture:
  - **Código de barras o código del producto** `BAL-001`, **Cantidad contada** `56` → **Agregar a la captura**.
  - `BAL-EQ1`, `20` → **Agregar a la captura**. (Si aparece `FIL-001`, `0`.)
  - **Guardar captura**, y después **Cerrar conteo**.
- **Debe ver:** el conteo cerrado, sin autorizar todavía. (El sistema esperaba **57** de `BAL-001`: se contó 1 menos.)

**9b. Autorizar la diferencia.**

- **Quién:** Gerente (quien contó no puede autorizar).
- **Dónde:** **Existencias → Conteos →** el conteo.
- **Captura:** en la línea de `BAL-001` (diferencia **−1**) deje marcada la casilla de autorizar; **Autorizar diferencias**; en la ventana confirme (el motivo es opcional).
- **Debe ver:** «Se generó el ajuste … con las diferencias autorizadas.» La existencia de `BAL-001` queda en **56**.

### Paso 10. Arqueo y corte (con una diferencia a propósito)

**10a. Arqueo (opcional, no cierra nada).**

- **Quién:** Cajero.
- **Dónde:** **Caja → Mi turno → Arqueo.**
- **Captura:** **Contado en Efectivo (valor de prueba)** `819.40`; deje las demás formas vacías (cuentan como cero); **Registrar arqueo**.
- **Debe ver:** «Arqueo registrado.» y **ninguna** cifra de lo esperado: el arqueo es a ciegas.

**10b. Cerrar el turno con 1.00 de diferencia.**

- **Quién:** Cajero; autoriza el Gerente.
- **Dónde:** **Caja → Mi turno → Cerrar turno (corte).**
- **Captura:** **Contado en Efectivo (valor de prueba)** `819.40` (1.00 menos de lo que debe haber); **Cerrar turno**.
- **Debe ver:** «Otra persona debe autorizar este corte…». Pulse **Esperar a otra persona**. El Cajero **todavía no ve** cuánto debía haber.
- **Qué sigue:**
  1. **Cerrar sesión.** Entra el **Gerente**: **Administración → Autorizaciones**. Pulse **Abrir la solicitud de Cajero de Prueba**, revise el dato de la **Diferencia**, y pulse **Aprobar** (si pide motivo: `Faltante de monedas, revisado en caja`).
  2. **Cerrar sesión.** Vuelve el Cajero: **Caja → Mi turno → Cerrar turno (corte)**, `819.40` otra vez (los mismos datos), **Cerrar turno**.
- **Debe ver (ahora sí):** «Turno cerrado», con la tabla **Esperado, contado y diferencia por forma de pago**:

  | Forma de pago | Esperado | Contado | Diferencia |
  |---|---|---|---|
  | Efectivo (valor de prueba) | $820.40 | $819.40 | **−$1.00** |
  | Tarjeta (valor de prueba) | $0.00 | $0.00 | $0.00 |
  | Transferencia (valor de prueba) | $0.00 | $0.00 | $0.00 |

  Pulse **Listo**.
- **Para probar un corte limpio** (opcional): abra otro turno con fondo `100.00`, sin vender, y ciérrelo contando `100.00`: diferencia `$0.00` y no pide autorización.

### Paso 11. Revisar reportes

- **Quién:** quien tenga permiso de reportes. Lo que el usuario no tenga permitido no se muestra, o dice que no tiene permiso.
- **Dónde:** menú **Reportes**. Hay una lista de reportes con un buscador por nombre.
- **Captura:** elija un reporte de la lista. En el periodo use los atajos **Hoy**, **Ayer**, **Esta semana**, **Este mes** o **Mes anterior**. Opcional: **Exportar** (descarga un archivo).
- **Debe ver:** la tabla con sus totales. Compare los importes con «Las cuentas del día» (abajo). Si no coinciden, anótelo (sección 7).

### Paso 12. Historial del cliente y comprobación de datos

- **Historial. Quién:** `admin`. **Dónde:** **Clientes → Terceros**, abrir `Transportes Ficticios SA`, sección **Historial**. **Debe ver** «Ventas y devoluciones» y «Cotizaciones» con los folios del día (cada sección sale según permisos y módulos habilitados; también pueden salir «Anticipos», «Seguimiento» y «Facturas», vacías).
- **Comprobar los datos. Quién:** quien tiene la cuenta de administrador de Windows. En una consola como administrador: `<carpeta de instalación>\comando.ps1 verificar-datos`. **Debe ver** una línea «pasa …» por comprobación y al final «Resultado: PASA», o «Resultado: PASA (parcial: hay módulos sin revisar).» con la lista de los módulos que no se revisaron. Solo lee. Si sale «FALLA», copie la salida completa (sección 7).

### Las cuentas del día

Todo en pesos, con IVA incluido. El precio de `BAL-001` es 116.00.

**Efectivo de la caja de `cajero1`** (esto es lo que el corte debe mostrar como «Esperado»):

| # | Operación | Entra o sale en efectivo | Efectivo acumulado |
|---|---|---|---|
| 1 | Fondo inicial | + 500.00 | 500.00 |
| 2 | Venta de contado, 2 × 116.00 = 232.00 (paga 300.00, cambio 68.00) | + 232.00 | 732.00 |
| 3 | Venta a crédito, 3 × 116.00 = 348.00 | 0.00 (queda por cobrar) | 732.00 |
| 4 | Abono del cliente | + 100.00 | 832.00 |
| 5 | Cotización: 1 × 104.40 = 104.40 (paga 200.00, cambio 95.60) | + 104.40 | 936.40 |
| 7b | Venta con tarjeta 98.00 y su cancelación | 0.00 (todo por tarjeta) | 936.40 |
| 7c | Devolución de 1 pieza de la venta de contado | − 116.00 | **820.40** |

Esperado en efectivo: **$820.40**. Contado: 819.40. Diferencia: **−1.00**. Tarjeta y transferencia: $0.00 (lo cobrado con tarjeta se devolvió completo).

**Existencia de `BAL-001`:**

| Después de | Existencia |
|---|---|
| Existencia inicial | 50 |
| Paso 2: contado (−2) | 48 |
| Paso 3: crédito (−3) | 45 |
| Paso 5b: pendiente de la cotización (−1) | 44 |
| Paso 6b: primera recepción (+6; la dañada no suma) | 50 |
| Paso 6c: segunda recepción (+6) | 56 |
| Paso 7c: devolución (+1) | 57 |
| Paso 9b: ajuste del conteo (−1) | **56** |

`BAL-EQ1` termina en **20** (vendida y cancelada) y `FIL-001` en **0**.

**Cliente `Transportes Ficticios SA`:** crédito 5,000.00; vendido a crédito 348.00; abonó 100.00; **saldo 248.00; disponible 4,752.00**. (La cotización del paso 5 se cobró en efectivo: no toca su saldo.)

**Ventas del día:** 232.00 + 348.00 + 104.40 = 684.40 vigentes, menos la devolución de 116.00 = **568.40** netos. La venta de 98.00 quedó cancelada. Compra: 473.10 (10 × 47.31).

---

## 4. Lista de comprobación de aceptación

Marque cada casilla solo si **vio** el resultado. Lo que el sistema debe **impedir** va en la segunda parte.

### 4.1 Lo que el sistema debe hacer

- [ ] Se instaló, se entró con `admin` y se cambió la contraseña.
- [ ] Las copias de los roles de origen existen y cada usuario tiene su asignación a «Toda la empresa».
- [ ] El turno abre con fondo $500.00.
- [ ] Venta de contado de 2 piezas: Total $232.00, cambio $68.00.
- [ ] Venta a crédito de 3 piezas: Total $348.00; no abre el cobro.
- [ ] Abono de $100.00: el saldo del cliente queda en $248.00 y el disponible en $4,752.00.
- [ ] Cotización con 10 % de descuento: total $417.60, autorizada por el Gerente, con folio y PDF.
- [ ] Paso 11: la sección Reportes abre la lista, un reporte del día carga y sus totales se comparan con «Las cuentas del día».
- [ ] Convertir 1 pieza: total $104.40; el Cajero la cobra con cambio $95.60.
- [ ] Compra de 10 piezas a 47.31: total $473.10.
- [ ] Primera recepción: Recibida 6, Dañada 1, Pendiente 4; el Almacenista no ve costos.
- [ ] Segunda recepción de 6 (2 de más): pide autorización y el Gerente la da.
- [ ] Cancelación de la venta con tarjeta: reembolso de $98.00 y la existencia de `BAL-EQ1` vuelve a 20.
- [ ] Devolución de 1 pieza: reembolso de $116.00 y la existencia de `BAL-001` sube 1.
- [ ] Búsqueda por vehículo: `BAL-001` y `BAL-EQ1` aparecen para Marca Ficticia / Modelo Uno / 2020 / Motor 2.0.
- [ ] Búsqueda por número alterno `ALT 9981x` encuentra `BAL-001`; por `BAL200B` encuentra `BAL-EQ1`.
- [ ] Conteo a ciegas: la diferencia −1 se autoriza y la existencia de `BAL-001` queda en 56.
- [ ] Corte: Esperado en efectivo $820.40, contado $819.40, diferencia −$1.00.
- [ ] Historial del cliente: aparecen sus ventas y cotizaciones del día.
- [ ] `verificar-datos` termina con «Resultado: PASA» o «Resultado: PASA (parcial: hay módulos sin revisar).».
- [ ] Al volver a entrar con el mismo usuario y contraseña, todo sigue en su lugar (los datos quedan guardados).

### 4.2 Lo que el sistema debe impedir

- [ ] **Vender sin existencia.** Cajero: **Venta**, `FIL-001`, **Cobrar** (F9). Sale «No hay existencia suficiente. Decide qué hacer con cada producto.» Si elige «Vender sin existencia (pide autorización)» el sistema responde «No hay existencia suficiente y la sucursal no permite vender sin existencia. Vende lo disponible o quita la línea.» Solo se puede quitar la línea o vender 0.
- [ ] **Descuento sin permiso.** Cajero: ponga `BAL-001` en el ticket, **Descuento o precio**, `10`, **Aplicar**: el renglón dice «Pide autorización». Al cobrar pide la autorización de otra persona; si se **Cancela**, la venta no se hace con descuento. (Ningún rol de origen da descuento sin autorización.)
- [ ] **Cajero no ve costos.** Con `cajero1` en el menú **no** aparece la sección Compras; en **Existencias** no están **Valuación** ni **Existencia inicial**; en **Catálogo** no está **Margen mínimo**; los productos no muestran costo.
- [ ] **Almacenista no ve costos.** En la compra, sin columnas **Costo** ni **Importe**, y no tiene **Historial de costos**.
- [ ] **Vendedor no cobra.** Con `vendedor1` no aparece el botón **Cobrar**; solo puede **Dejar pendiente de cobro**.
- [ ] **Vender a crédito al público en general.** Sin cliente, **Vender a crédito** está apagado y lo explica.
- [ ] **Corte con diferencia sin autorización.** El corte de 819.40 no cierra hasta que el Gerente lo aprueba.
- [ ] **Corte a ciegas.** Antes de cerrar, ninguna pantalla del Cajero muestra lo esperado ni la diferencia.
- [ ] **Recibir de más sin autorización.** La segunda recepción no se confirma sin el Gerente.
- [ ] **Cancelar o devolver sin autorización.** No se completa hasta que otra persona autoriza.
- [ ] **Autorizar lo propio.** Quien contó el inventario no puede autorizar sus propias diferencias.
- [ ] **Cobrar sin turno.** Antes del paso 1, con `cajero1` sin turno abierto, ponga un producto en el ticket y pulse **F9**: dice «No tienes un turno abierto. Ábrelo en Caja para poder cobrar.»
- [ ] **Una pantalla sin permiso.** Con `cajero1` el menú no muestra **Administración**.

---

## 5. Atajos de teclado

Solo los que existen hoy en la aplicación. En algunas laptops las teclas **F** requieren sostener **Fn**.

| Tecla | Dónde | Qué hace |
|---|---|---|
| **Ctrl+K** | Cualquier pantalla | Abre la paleta de comandos (cambiar tema, bloquear pantalla, cerrar sesión, ir a una pantalla) |
| **F2** | Venta; Catálogo → Buscar partes | Va al campo de búsqueda |
| **F3** | Venta | Elegir cliente |
| **F4** | Venta | Consultar el precio de un producto sin tocar el ticket; al cerrar, el foco vuelve a la búsqueda (IT-164) |
| **F8** | Venta | Dejar la venta **En espera** |
| **F9** | Venta | Cobrar |
| **Alt+C** | Venta | **Vender a crédito** |
| **Alt+V** | Catálogo → Buscar partes | Elegir o cambiar el vehículo |
| **Alt+N** | Usuarios, Roles, Sucursales, PCs, Conceptos, Terceros, Unidades | Nuevo registro |
| **Alt+B** | Usuarios, Conceptos, Terceros, Unidades | Va al campo de búsqueda de la lista |
| **Enter** | Ventana de cobro; captura de conteo; búsqueda de venta | Cobra (el efectivo ya trae el total); agrega la lectura; agrega el primer resultado |
| **Tab** | Cantidad del ticket | Confirma la cantidad y recalcula el total |
| **Esc** | Paneles y ventanas | Cierra |

---

## 6. Qué todavía no hace

- **Facturación.** Las pantallas están construidas (facturar, facturas, factura global, cola, cancelar y sustituir, descartar y verificar), pero con la bandera `fis` **apagada**: en el paquete instalado no aparecen y las ventas no se timbran. Se prueban aparte, solo desde el código fuente y contra un simulador, con la [guía de facturación](guia-prueba-facturacion.md). Los catálogos del SAT no se cargan desde pantalla: el instalador los carga si el paquete los trae, y el administrador del servidor puede cargar uno con el comando `cargar-catalogos-fiscales <zip>` (con `--reactivar` vuelve a una versión reemplazada). Quien prueba la tienda no necesita ese comando.
- **Reportes.** Sí están en el menú (paso 11). Esta guía no revisa cada reporte uno por uno ni la exportación a todos los formatos.
- **Seguimiento de clientes (CRM).** Encendido en esta versión: la sección **Seguimiento** está en el menú, con las tareas y las interacciones de cada cliente, **Mis pendientes** en el inicio, una pestaña en la ficha del cliente y el registro de seguimiento desde las cotizaciones. Lo que ve cada usuario depende de sus permisos. Esta guía no tiene un paso propio para CRM: si lo prueba, anótelo con el formato de la sección 7. No hay recordatorios automáticos.
- **Taller.** Por DEC-336 va encendido en toda instalación, a partir del instalador que incluya IT-1123. En un paquete anterior sigue apagado y la sección Taller, si aparece en el menú, dice «Esta pantalla llega en una entrega posterior». Se prueba en la instalación normal; la demostración lo trae con datos ya cargados (sección 9).
- Otras ausencias: sucursales conectadas entre sí (no hay central instalado; ver sección 10), tienda en línea, IA por foto o voz, nómina, contabilidad completa.
- **Respaldo.** El indicador «Sin respaldo» en rojo es normal en una prueba (el respaldo programado se configura aparte).

---

## 7. Cómo reportar un problema

Cuanto más exacto, más rápido se arregla. Anote **en el momento**, no de memoria:

1. **Quién:** usuario y papel (por ejemplo, `cajero1`, Cajero).
2. **Dónde:** el camino del menú (por ejemplo, «Caja → Mi turno») y el **paso de esta guía** (por ejemplo, «paso 2, punto 3»).
3. **Qué escribió:** los valores exactos, tal cual (cantidades, códigos, clientes).
4. **Qué esperaba ver** (lo que dice esta guía) y **qué pasó**.
5. **El mensaje, copiado letra por letra** (los mensajes rojos o amarillos de la pantalla).
6. **Una captura de pantalla** de toda la ventana: **Windows + Shift + S**, o la tecla **Impr Pant** y pegar en un documento.
7. **La hora** (aproximada) y el **folio** del documento, si lo hay.
8. **¿Se repite?** Si lo intentó otra vez, qué pasó.
9. La **versión** instalada (el archivo `VERSION` de la carpeta del paquete) y el navegador (Edge o Chrome).

**Nunca** anote contraseñas, datos de personas reales ni de clientes reales.

**Aclaración útil:** si una pantalla pide una autorización o dice «No tienes permiso…», **no es una falla**, es la regla; anótelo solo si no coincide con esta guía.

---

## 8. Integrado en `main` (PR 105 a 109)

Ya integrado: PR 105 (rama `iter/tanda-e1c-2026-12-04`), PR 107 (`iter/tanda-e1d-2026-12-04`, que incluye la anterior), PR 108 (`iter/tanda-e1e-2026-12-04`) y PR 109 (`iter/tanda-e1f-2026-12-04`). El PR 106 (instalador, IT-155) no tiene pasos aquí. Las filas siguen como guion de prueba; no se volvieron a probar en el navegador al actualizar esta guía. Para el POS, la tecla F4 (consulta de precio) ya está en la §5.

| Rama | Qué probar | Debe ver |
|---|---|---|
| E1C | Paso 9: quien contó intenta autorizar su propia diferencia desde la autorización en la misma terminal | No se acepta |
| E1C | **Compras**, devolver al proveedor más de lo que hay | No ofrece dejar existencia negativa |
| E1C | Recibir un traspaso con una línea repetida | Se mide la suma de las dos |
| E1C | Con FIS: dar de alta dos clientes con el mismo RFC genérico | No avisa duplicado |
| E1D | **Compras → Sugerencia de compra**, con un mínimo y punto de reorden definidos en **Existencias → Mínimos y máximos** | Columnas «Disponible», «En tránsito», «Sugerida», «Pendiente de recibir», «Pendiente sin almacén» y «A comprar»; sin máximo, «Sin máximo definido»; sin nada que resurtir, «Ningún producto necesita resurtido» |
| E1D | Tarea programada que falla (no se provoca a mano) | Junto al respaldo, «1 tarea con falla» |

---

## 9. Taller (DEC-336: encendido en toda instalación)

A partir del instalador que incluya IT-1123, el taller está encendido en la instalación de las secciones 1 a 3 y se prueba ahí;
la `fis` sigue apagada. Con un paquete anterior (por ejemplo el 2026.12.13.1) el taller sigue apagado y solo se prueba en la
**demostración**. La demostración (modo 3) trae además datos del taller ya cargados: se instala en un equipo o carpeta aparte, con la [guía de instalación de la demostración](Demo-BD/guia-instalacion-demo.md), y se
sigue el [guion de demostración del taller](aceptacion/guion-demo-e2.md). Sus usuarios están en [usuarios y accesos](Demo-BD/usuarios-y-accesos.md); las contraseñas
temporales salen al instalar y se muestran una sola vez.

**El guion se quedó atrás en dos puntos.** Ya existen en `main`, pero el paquete tiene que armarse después de que se
fusionaron (el instalador 2026.12.13.1 **no** los trae):

- **Terminar el trabajo.** Después del paso 15, `arosales` abre la orden **T** y pulsa **Terminar el trabajo** (lo
  puede hacer el técnico responsable o el jefe de taller). **Debe ver** la orden en control de calidad. Si faltan
  condiciones, la pantalla las enumera; anótelas. Con esto se puede seguir con **T** desde el paso 17 hasta la entrega.
- **Cancelar mano de obra.** En la pestaña **Trabajo** de la orden está **Cancelar línea**.

**Pantallas que el guion no recorre.** Cada botón aparece solo con el permiso y en el estado que lo admite; si no sale,
anote el usuario y el estado de la orden.

| Qué probar | Dónde | Debe ver |
|---|---|---|
| **Cancelar actividad** (una sin terminar) y **Corregir tramo** (jefe de taller; pide motivo) | Ficha de la orden, pestaña **Trabajo** | El cambio queda en la lista; un horario que se encima con otro se rechaza en el campo de inicio |
| **Recomendaciones de órdenes anteriores** → **Atender en esta orden** | Arriba en la ficha de una orden abierta de una unidad con recomendaciones pendientes | Pide confirmación |
| **Reingresar** una pieza ya consumida | Acciones de la ficha | No deja reingresar más de lo devuelto y dice cuánto se puede |
| **Cobro complementario** y **Volver a cerrar** | Pestaña **Entrega** | **Calcular total** antes de cobrar; sin importe no ofrece cobrar |
| **Pasar a crédito** | Pestaña **Entrega**, orden lista para entrega | El estado del pago lo muestra la pantalla |
| **Garantías activas** | Recepción, al elegir la unidad de una orden ya entregada | La garantía registrada al entregar |
| Sin conexión con el servidor | Cualquier pantalla del taller | Los botones que escriben quedan apagados y lo capturado no se borra |

Para reportar un problema, use la sección 7. No capture datos reales.

## 10. Portal central (solo desde el código fuente)

El portal **no se instala**: no hay central desplegado. Solo se puede probar en la computadora de quien tiene el código,
con datos inventados. Hace falta lo de `refaccionarias-platform/src/backend/LEEME.md` (SDK de .NET 10 y Docker), Node
(versión de `src/frontend/.nvmrc`) y una aplicación de códigos de segundo factor en el teléfono.

### 10.1 Arrancar

Desde `refaccionarias-platform/src/backend`:

1. Siga los pasos 1 a 3 de «Levantar el servidor» de ese LEEME (archivo `.env`, MySQL y cargar las variables).
2. Cree una base vacía para el central:
   `docker compose --env-file desarrollo/.env -f desarrollo/docker-compose.yml exec mysql mysql -uroot -p -e "CREATE DATABASE portal_prueba"`
3. En esa misma terminal cambie tres cosas:
   - En `Plataforma__BaseDatos__CadenaConexion`, `Database=portal_prueba`.
   - `ASPNETCORE_URLS=http://127.0.0.1:5090`
   - Dos llaves nuevas: `Plataforma__Portal__LlaveDeSecretos` (32 bytes en Base64) y `Plataforma__Portal__ClaveAdicional`
     (32 bytes o más, en Base64). En macOS o Linux cada una sale con `openssl rand -base64 32`. Sin ellas el central no
     arranca. No las guarde en el repositorio.
4. Cree el primer administrador (correo inventado):
   `dotnet run --project Anfitrion.Central -- invitar-administrador --correo admin@example.com --nombre "Organización de prueba"`
   **Debe ver** «Organización creada», una invitación de un solo uso y cuándo vence. Anote el código.
5. Arranque: `dotnet run --project Anfitrion.Central`
6. En otra terminal, desde `refaccionarias-platform/src/frontend`: `npm ci` y luego `npm run portal`. Abra
   `https://localhost:4300/invitacion`. El navegador avisa que el certificado no es de confianza: acéptelo para esa prueba.

### 10.2 Probar

| # | Qué hacer | Debe ver |
|---|---|---|
| 1 | **Aceptar invitación:** código, nombre y una contraseña inventada de 12 caracteres o más; **Crear mi cuenta** | «Cuenta creada», con el secreto **una sola vez**. Agréguelo a la aplicación de códigos antes de salir |
| 2 | **Ya lo agregué: entrar**; correo y contraseña; **Entrar**; **Código de la aplicación**; **Confirmar** | Pantalla **Mis sesiones** |
| 3 | **Códigos de recuperación** | Códigos nuevos, una sola vez. Con uno se puede entrar en lugar del código de la aplicación |
| 4 | **Empresas → Nueva empresa:** razón social inventada, identificador fiscal genérico `XAXX010101000`, moneda `MXN`, zona horaria `America/Mexico_City`; **Guardar** | La empresa en la lista |
| 5 | **Sucursales → Nueva sucursal:** empresa, código `S1`, nombre inventado, zona vacía; **Guardar** | La sucursal con la zona de la empresa |
| 6 | En la sucursal, **Código: nueva** | El código **una sola vez**. **Ya lo entregué** lo quita |
| 7 | **Invitar administrador:** otro correo inventado; **Invitar** | El código de invitación, una sola vez. Si pide repetir el segundo factor, es la regla |
| 8 | Recargar la página | Vuelve a pedir que entre |

**Lo que no se puede probar así:** enlazar una sucursal de verdad (el comando `enlazar-central` exige que el central
atienda por `https://`) y, por lo tanto, ver su sincronización. La pantalla de estado de las sucursales, conservar la
sesión al recargar y que el central sirva el portal por sí mismo están en pull requests sin fusionar.
