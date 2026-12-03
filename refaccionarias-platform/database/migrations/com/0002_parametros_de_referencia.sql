-- IT-062: el parametro de COM que apunta a un almacen declara a que se refiere (la columna nace en core/0014). La pantalla ofrece solo
-- almacenes no vendibles, por nombre; ya no se pide ningun identificador.
UPDATE core_parametro_definicion
SET referencia = 'inv.almacen_no_vendible',
    descripcion = 'Almacen no vendible que recibe lo danado cuando com.danados_destino es noVendible. Se elige por nombre. Sin valor: la recepcion debe indicarlo por linea.'
WHERE codigo = 'com.almacen_danados';
