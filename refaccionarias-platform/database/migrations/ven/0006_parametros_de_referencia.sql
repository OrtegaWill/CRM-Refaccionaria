-- IT-062: los tres parametros de VEN que apuntan a un registro declaran a que se refieren (la columna nace en core/0014). La pantalla
-- ofrece los registros por nombre; ya no se pide ningun identificador.
UPDATE core_parametro_definicion
SET referencia = 'inv.almacen',
    descripcion = 'Almacen del que sale la venta de mostrador cuando la linea no indica uno. Se elige por nombre. Vacio por omision.'
WHERE codigo = 'ven.almacen_venta';

UPDATE core_parametro_definicion
SET referencia = 'cat.lista_precio',
    descripcion = 'Lista de precios de los clientes que no tienen una propia. Se elige por nombre. Vacio por omision.'
WHERE codigo = 'ven.lista_precio_por_omision';

UPDATE core_parametro_definicion
SET referencia = 'inv.almacen_no_vendible',
    descripcion = 'Almacen no vendible a donde regresa una pieza devuelta como no vendible cuando la linea no indica uno. Se elige por nombre. Vacio por omision.'
WHERE codigo = 'ven.almacen_no_vendible';
