# Guía: probar la facturación en la demo (sandbox de CFDI Express)

IT-591 e IT-594, DEC-271. Solo **ambiente de pruebas** del proveedor: nada de lo que se timbre aquí tiene validez fiscal (el PDF dice
«SIN VALIDEZ FISCAL»). La llave `sk_test_` **no viene en el paquete ni en la base**: la captura usted una vez en la pantalla.

## Qué deja listo la instalación de demostración
- El servidor con el adaptador de CFDI Express activo en el ambiente `test` (`https://api.cfdi.express`). Solo la
  instalación marcada demo lo tiene; la instalación normal no cambia. Restablecer a limpia o desinstalar lo quita.
- La bandera `fis` encendida en pantalla (IT-589).
- Emisor de pruebas ya dado de alta en la cuenta del sandbox: RFC `CACX7605101P8`, XOCHILT CASAS CHAVEZ, régimen 612,
  ambiente `pruebas`. La sucursal usa su código postal, `36257` (el proveedor exige que coincidan).
- Claves del SAT por producto, unidades, IVA 16 %, formas de pago y cuatro clientes con datos fiscales de prueba del SAT
  (XIA190128J61, IIA040805DZ4, URE180429TM6, EKU9003173C9). Los cuatro timbraron en el sandbox el 2026-12-13.

## Pasos (una sola vez, solo en pantalla)
1. Instale la demo como siempre (`instalar-demo.sh` o `instalar-demo.ps1`; guía de instalación de la demo) y entre como
   `demo.admin` con la contraseña temporal que muestra el instalador.
2. En el tablero del sandbox de CFDI Express, copie dos datos: la **llave de API** de pruebas (`sk_test_…`) y el **id del
   emisor** `CACX7605101P8` (sección de emisores).
3. **Configuración fiscal → Proveedor de timbrado:** ambiente **Pruebas**; pegue la llave en «Llave de API» y el id en «Id
   del emisor en CFDI Express»; pulse **Guardar llave**. Al guardar, CFDI Express queda como el proveedor del emisor. La
   llave se guarda cifrada y no se vuelve a mostrar; el id sí se muestra.
4. Pulse **Probar**: debe decir que el proveedor respondió.
5. La lista de preparación ya no pide nada. **No hace falta subir certificado:** el CSD vive en el proveedor, que sella.

## Probar
1. En el punto de venta, venda a uno de los cuatro clientes con datos fiscales (o a cualquier cliente y elija a quién
   facturar) y cobre.
2. En Facturación, facture la venta: uso `G03`; si se cobró con tarjeta y efectivo, elija la forma de pago.
3. En unos segundos el comprobante pasa a **Timbrado**; puede bajar el XML y el PDF. Si queda en espera, la bitácora del
   comprobante dice el motivo.

## Para el equipo: comprobación automática
`herramientas-demo/GeneradorDemo.Pruebas/FacturacionEnElSandboxPruebas` genera una base demo de un día, levanta el
servidor con la misma configuración que deja el instalador, hace los pasos de arriba por las mismas rutas que la pantalla
(sin SQL ni certificado) y timbra una venta por cada receptor de la demo. Solo corre con
`PLATAFORMA_SANDBOX_CFDIEXPRESS_LLAVE` (ruta del archivo con la llave, nunca el valor) y `PLATAFORMA_SANDBOX_CFDIEXPRESS_URL`;
la CI no las tiene. Consume cuatro timbres de prueba por corrida.
