-- SPEC-FIS-002 §6.1.1 y DEC-245 (B5; IT-424, FX4): tolerancia del total que calcula el proveedor frente al armado, en centavos por comprobante.
-- El contador fijo 1 centavo (0.01 pesos); se puede cambiar sin tocar codigo.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f2000b'), 'fis.tolerancia_centavos', 'fis', 'Diferencia maxima en centavos entre el total que calcula el proveedor y el del armado, por comprobante.', 'entero', NULL, 0, NULL, 'empresa', '1', UTC_TIMESTAMP(3));
