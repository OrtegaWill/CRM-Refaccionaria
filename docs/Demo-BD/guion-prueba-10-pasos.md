# Guion de prueba de la demostración, 10 pasos (aceptación de Ortega)

Datos inventados y verosímiles, sin la palabra «demo» en ningún nombre (la base se reconoce por su marca `tipo=demo`). Paquete: `instalacion-demo-1.0.0-demo-<linux-x64|win-x64>` (carpeta de salida de `regenerar-demo.sh`, fuera del repositorio). Detalle y opciones: `guia-instalacion-demo.md`. Resultado de la validación previa: `reporte-validacion.md`.

1. **Preparar el equipo.** Windows 10/Server 2016+ de 64 bits con PowerShell como administrador (o Linux con systemd). Que no haya otra instalación en la misma carpeta, o usar `-JuntoAOtraInstalacion`. Descomprimir el paquete.
2. **Instalar.** Desde `demo\`: `.\instalar-demo.ps1 -Direccion <nombre-o-ip>` (Linux: `sudo ./instalar-demo.sh --direccion <nombre-o-ip>`). Debe terminar con código 0.
3. **Anotar lo que muestra la pantalla, una sola vez:** URL, tabla de usuarios con su contraseña temporal, código de activación de la PC (15 minutos) y huella de la autoridad local. No se vuelve a mostrar.
4. **Abrir la URL** en el navegador (aceptar la autoridad local si se pide) y **activar la PC** con el código. Si venció, se genera otro con el comando `codigo-primera-pc` (ver la guía).
5. **Entrar como `relizondo`** con su temporal; el sistema obliga a cambiarla. Revisar que hay catálogo (600 productos), clientes (41), proveedores (8) y que el módulo fiscal y el de taller aparecen apagados.
6. **Entrar como `druiz`:** abrir turno, vender un producto (efectivo y luego tarjeta más efectivo), cobrar.
7. **Devolver** una venta con la autorización de `lmendez`. El cajero ve la solicitud como reservada (corte ciego): es lo esperado.
8. **Como `caguilar` y `bramirez`:** crear una compra, recibirla (también parcial) y ver el kardex del producto y un ajuste.
9. **Corte y cierre:** con `druiz` hacer el arqueo y el corte; con `lmendez`, autorizar una diferencia si la hay y cerrar el turno.
10. **Reportes y CRM:** ventas por día (historia del 25-sep al 8-dic-2026), inventario, cuentas por cobrar y por pagar, y el embudo de CRM. Probar que `tespinoza` NO puede entrar (desactivado, 401).

**Si algo falla:** anota el paso, el mensaje y la hora; no se corrige a mano. **Al terminar:** `desinstalar` con `--borrar-todo --confirmo-borrar-todo` (en Linux y Windows cierra el servicio; el puerto del cortafuegos se cierra a mano, pendiente conocido). **Aceptación:** si los 10 pasos pasan, la demo queda aceptada por Ortega; lo que falle se registra en `reporte-validacion.md`.
