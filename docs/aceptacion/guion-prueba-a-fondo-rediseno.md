# Guion de la prueba a fondo del rediseño (IT-899)

> Para Ortega, sobre `main`. Se ejecuta en una PC (1366×768 o más) y en un celular (Android o iPhone, navegador del sistema), en tema claro y oscuro, con la base de demostración. Datos ficticios: no se piden datos reales, IP, dominio ni RFC. Instalar y actualizar en Windows no entra aquí (es de OpenCode).
> Marca cada paso: ✅ pasa · ❌ falla (anota qué viste) · ➖ no aplica. Lo ❌ vuelve al coordinador como defecto. Un paso marcado **pendiente de fusión** depende de un PR que aún no está en `main`: pruébalo cuando llegue.
> No lo he ejecutado en pantalla; sale de las fichas citadas.

## 1. Antes de empezar
1. Anota la versión instalada y el equipo (PC y celular, navegador). Ficha: la de la versión.
2. Entra como administrador: la barra muestra el estatus «Base de demostración». ✅/❌
3. Ten a mano un usuario cajero para el paso 4.

## 2. Encabezado (en todas las pantallas)
1. Se ven el logo y el nombre del negocio, Comandos (Ctrl K), avisos, usuario, tema, bloquear y salir. IT-837, IT-873.
2. Hay como máximo cinco estatus a la vista y el resto en «Más (n)»; el contador cuadra con lo oculto. IT-888 g.
3. El encabezado queda fijo al bajar la página. IT-873.
4. En celular nada se encima ni se parte en dos renglones sin espacio; todo se alcanza con el dedo. IT-873.

## 3. Cada menú
Recorre Inicio, Venta, Ventas, Caja, Existencias, Compras, Crédito, Catálogo, Terceros (texto por confirmar: no se encontró en la pantalla), Seguimiento, Reportes, Fiscal (texto por confirmar: no se encontró en la pantalla), Administración y, si está activo, Taller. En cada uno:
1. Las pestañas se parecen al prototipo (`Prototipo/`) y las menos usadas están en «Más opciones».
2. Cada tabla: encabezado fijo al bajar, desplazamiento propio, 50 filas por página y paginación compacta.
3. Ningún título, nombre ni importe aparece cortado con «…» sin poder verlo completo.
4. Los filtros vuelven a «Todos» al limpiarlos.
5. Las fechas aceptan calendario y escritura, y validan un valor imposible.
6. Los botones de los formularios van a la derecha (en Taller, salvo celdas de tabla; el asistente de Recepción queda centrado). IT-888 b.
7. Dos menús distintos muestran el mismo componente (tabla, pestañas, botón) con el mismo aspecto.

## 4. Venta
1. Al abrir, aparecen los 20 más vendidos. IT-873.
2. Las flechas mueven la selección y el doble clic agrega el artículo.
3. Enter con la búsqueda vacía **no** agrega nada. IT-888 h.
4. Escribe una cantidad a mano; aplica un descuento por renglón (si hay dos, rige el mayor: no se suman).
5. Cobra la venta con el usuario cajero; el ticket y el total cuadran.
6. En celular, tocar un campo de la lista no abre el teclado sin necesidad.

## 5. Seguimiento > Por seguir
1. En «Documento», la opción «Todos» junta cotizaciones y presupuestos, con la columna «Documento». IT-888 a.
2. Las acciones de cada fila corresponden al tipo de esa fila.

## 6. Caja > Mi turno (IT-881)
1. Cuatro indicadores: cobros, pendientes, entradas y salidas, con sus notas.
2. Se ven con el mismo aspecto que las demás pantallas con indicadores; en celular, dos por renglón.

## 7. Compras > recepción
1. El campo se llama «Almacén de destino (opcional)»; la recepción se puede guardar sin llenarlo. IT-888 e.

## 8. Fiscal
1. «Factura consolidada» y «Factura global» están en sus pantallas, sin mezclarse. IT-888.
2. Nada de timbrado productivo: solo modo demo (DEC-295).

## 9. Celular, en general
1. Riel o barra inferior usable con una mano.
2. Los paneles laterales ocupan toda la pantalla y se cierran.
3. Los diálogos caben sin cortarse.
4. La página no se desplaza de lado.

## 10. Tema oscuro
Repite los pasos 3, 4 y 9 en dos menús: texto legible, sin fondos blancos sueltos, bordes visibles, estatus y avisos con contraste.

## 11. Qué anotar al fallar
Pantalla y menú, equipo y navegador, tema (claro u oscuro), paso de este guion y una captura.
