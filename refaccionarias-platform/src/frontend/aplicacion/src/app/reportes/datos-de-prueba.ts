import type { ColumnaDeReporte, DefinicionDeReporte, RespuestaDeReporte } from '@nucleo/reportes';

/** Datos de prueba de REP (IT-057). Todos inventados: ninguna cifra ni persona es del negocio. */
export const REP = '/api/v1/rep';

const FILTRO_PERIODO = [
  { clave: 'desde', titulo: 'Desde', tipo: 'fecha', obligatorio: true },
  { clave: 'hasta', titulo: 'Hasta', tipo: 'fecha', obligatorio: true },
];

export const DEF_VENTAS: DefinicionDeReporte = {
  reporte: 'ventas',
  titulo: 'Ventas por periodo',
  grupo: 'Ventas',
  tiempo: 'periodo',
  filtros: [
    ...FILTRO_PERIODO,
    {
      clave: 'agrupar',
      titulo: 'Agrupar por',
      tipo: 'lista',
      obligatorio: false,
      opciones: ['dia', 'vendedor'],
    },
    { clave: 'vendedorId', titulo: 'Vendedor', tipo: 'id', obligatorio: false, conOpciones: true },
    { clave: 'marca', titulo: 'Marca', tipo: 'texto', obligatorio: false },
  ],
  agrupaciones: ['dia', 'vendedor'],
  totales: [{ clave: 'ticketsAbiertos', titulo: 'Tickets sin cerrar', tipo: 'entero' }],
  formatos: ['xlsx', 'pdf'],
  admiteEmpresa: false,
};

export const DEF_MARGENES: DefinicionDeReporte = {
  reporte: 'margenes',
  titulo: 'Márgenes',
  grupo: 'Márgenes',
  tiempo: 'periodo',
  filtros: FILTRO_PERIODO,
  agrupaciones: null,
  formatos: ['xlsx'],
  admiteEmpresa: false,
};

export const DEF_EXISTENCIAS: DefinicionDeReporte = {
  reporte: 'existencias',
  titulo: 'Existencias y valuación',
  grupo: 'Inventario',
  tiempo: 'momento',
  filtros: [
    { clave: 'incluirCero', titulo: 'Incluir saldos en cero', tipo: 'logico', obligatorio: false },
  ],
  agrupaciones: null,
  formatos: ['xlsx', 'pdf'],
  admiteEmpresa: false,
};

/** Las filas suman 300.30 y el servidor manda 300.33 con un ajuste de 0.03: lo que se ve es lo del servidor. */
export const VENTAS_POR_DIA: RespuestaDeReporte = {
  reporte: 'ventas',
  periodo: { desde: '2026-12-01', hasta: '2026-12-07', zona: 'America/Mexico_City' },
  alcance: 'sucursal',
  generadoEn: '2026-12-03T10:00:00-06:00',
  moneda: 'MXN',
  agrupar: 'dia',
  columnas: [
    { clave: 'dia', titulo: 'Día', tipo: 'fecha' },
    { clave: 'documentos', titulo: 'Documentos', tipo: 'entero' },
    { clave: 'ventaNeta', titulo: 'Venta neta', tipo: 'importe' },
  ],
  datos: [
    { dia: '2026-12-01', documentos: 2, ventaNeta: 100.1 },
    { dia: '2026-12-02', documentos: 3, ventaNeta: 200.2 },
  ],
  totales: { documentos: 5, ventaNeta: 300.33, redondeo: 0.03 },
  avisos: [],
  pagina: 1,
  tamano: 50,
  total: 2,
};

/** Un servidor que se equivoca y manda costo y margen: la pantalla no debe mostrarlos sin permiso. */
export const MARGENES: RespuestaDeReporte = {
  reporte: 'margenes',
  periodo: { desde: '2026-12-01', hasta: '2026-12-07', zona: 'America/Mexico_City' },
  alcance: 'sucursal',
  generadoEn: '2026-12-03T10:00:00-06:00',
  moneda: 'MXN',
  columnas: [
    { clave: 'producto', titulo: 'Producto', tipo: 'texto' },
    { clave: 'ventaSinImpuesto', titulo: 'Venta sin impuesto', tipo: 'importe' },
    { clave: 'costo', titulo: 'Costo', tipo: 'importe' },
    { clave: 'margen', titulo: 'Margen', tipo: 'importe' },
    { clave: 'margenPorcentaje', titulo: 'Margen %', tipo: 'porcentaje' },
  ],
  datos: [
    {
      producto: 'Producto de prueba',
      ventaSinImpuesto: 500,
      costo: 321.12,
      margen: 178.88,
      margenPorcentaje: 35.78,
    },
  ],
  totales: { ventaSinImpuesto: 500, costo: 321.12, margen: 178.88 },
  avisos: [],
  pagina: 1,
  tamano: 50,
  total: 1,
};

export const HOY_DE_LA_SUCURSAL = '2026-12-03';
export const LISTA = (...d: DefinicionDeReporte[]) => ({ datos: d, hoy: HOY_DE_LA_SUCURSAL });

const P = [
  {
    clave: 'desde',
    titulo: 'Desde',
    tipo: 'fecha',
    obligatorio: true,
    opciones: null,
    conOpciones: false,
  },
  {
    clave: 'hasta',
    titulo: 'Hasta',
    tipo: 'fecha',
    obligatorio: true,
    opciones: null,
    conOpciones: false,
  },
];
const F = (
  clave: string,
  titulo: string,
  tipo: string,
  conOpciones: boolean,
  opciones: string[] | null = null,
) => ({
  clave,
  titulo,
  tipo,
  obligatorio: false,
  opciones,
  conOpciones,
});
const base = {
  grupo: 'Márgenes',
  tiempo: 'periodo',
  agrupaciones: [],
  totales: [],
  formatos: ['xlsx'],
  admiteEmpresa: false,
};

/** Forma real de `GET /rep` (ConsultarReportes.cs) para márgenes, bajo margen y excepciones; solo cambian los datos. */
export const REP_REAL = {
  datos: [
    {
      ...base,
      reporte: 'margenes',
      titulo: 'Márgenes',
      agrupaciones: ['producto', 'marca', 'categoria'],
      filtros: [
        ...P,
        F('agrupar', 'Agrupar por', 'lista', false, ['producto', 'marca', 'categoria']),
        F('vendedorId', 'Vendedor', 'id', true),
        F('marca', 'Marca', 'texto', true),
        F('categoria', 'Categoría', 'texto', true),
      ],
    },
    {
      ...base,
      reporte: 'ventas-bajo-margen',
      titulo: 'Ventas bajo margen',
      filtros: [
        ...P,
        F('vendedorId', 'Vendedor', 'id', true),
        F('autorizadorId', 'Autorizador', 'id', true),
      ],
    },
    {
      ...base,
      reporte: 'excepciones',
      titulo: 'Excepciones y autorizaciones',
      grupo: 'Control',
      filtros: [
        ...P,
        F('accion', 'Acción', 'texto', true),
        F('estado', 'Estado', 'lista', false, [
          'pendiente',
          'aprobada',
          'rechazada',
          'vencida',
          'usada',
        ]),
        F('solicitanteId', 'Solicitante', 'id', true),
        F('autorizadorId', 'Autorizador', 'id', true),
        F('soloAutoautorizadas', 'Solo autoautorizadas', 'logico', false),
      ],
    },
  ],
};

/** Los tres reportes de compras de IT-466 (forma de `ReportesDeComprasDefinidos.cs`); datos inventados. */
const FC = (clave: string, titulo: string, tipo: string, opciones?: string[]) => ({
  clave,
  titulo,
  tipo,
  obligatorio: false,
  ...(opciones ? { opciones } : {}),
});
export const DEF_COMPRAS_PROVEEDOR: DefinicionDeReporte = {
  reporte: 'compras-proveedor',
  titulo: 'Compras por proveedor',
  grupo: 'Compras',
  tiempo: 'periodo',
  filtros: [...FILTRO_PERIODO, FC('proveedorId', 'Proveedor', 'id'), FC('q', 'Buscar', 'texto')],
  agrupaciones: null,
  formatos: ['xlsx', 'pdf'],
  admiteEmpresa: false,
};
export const DEF_PENDIENTES: DefinicionDeReporte = {
  reporte: 'pendientes-recibir',
  titulo: 'Pendientes de recibir',
  grupo: 'Compras',
  tiempo: 'momento',
  filtros: [FC('almacenId', 'Almacén', 'id'), FC('q', 'Buscar', 'texto')],
  agrupaciones: null,
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
export const DEF_ABIERTAS: DefinicionDeReporte = {
  reporte: 'ordenes-abiertas',
  titulo: 'Requisiciones y órdenes abiertas',
  grupo: 'Compras',
  tiempo: 'momento',
  filtros: [
    FC('proveedorId', 'Proveedor', 'id'),
    FC('tipo', 'Tipo', 'lista', ['requisicion', 'orden']),
  ],
  agrupaciones: null,
  totales: [
    { clave: 'requisiciones', titulo: 'Requisiciones', tipo: 'entero' },
    { clave: 'ordenes', titulo: 'Órdenes', tipo: 'entero' },
    { clave: 'importe', titulo: 'Importe', tipo: 'importe' },
  ],
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
/** Con importe: se manda así para probar que sin `cat.costo.consultar` la pantalla igual lo esconde. */
export const ABIERTAS: RespuestaDeReporte = {
  ...VENTAS_POR_DIA,
  reporte: 'ordenes-abiertas',
  periodo: null,
  agrupar: null,
  columnas: [
    { clave: 'tipo', titulo: 'Tipo', tipo: 'texto' },
    { clave: 'folio', titulo: 'Folio', tipo: 'codigo' },
    { clave: 'importe', titulo: 'Importe', tipo: 'importe' },
  ],
  datos: [{ tipo: 'orden', folio: 'OC-0001', importe: 2417.63 }],
  totales: { registros: 1, requisiciones: 0, ordenes: 1, importe: 2417.63 },
  total: 1,
};

/** Reportes de por pagar y antigüedad (IT-469, SPEC-REP-002); datos inventados. */
export const DEF_POR_PAGAR: DefinicionDeReporte = {
  reporte: 'por-pagar',
  titulo: 'Por pagar por proveedor',
  grupo: 'Por pagar',
  tiempo: 'momento',
  filtros: [
    { clave: 'proveedorId', titulo: 'Proveedor', tipo: 'id', obligatorio: false },
    { clave: 'soloVencidos', titulo: 'Solo vencidos', tipo: 'logico', obligatorio: false },
  ],
  agrupaciones: null,
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
export const DEF_ANTIGUEDAD: DefinicionDeReporte = {
  reporte: 'antiguedad',
  titulo: 'Antigüedad de saldos',
  grupo: 'Por pagar',
  tiempo: 'momento',
  filtros: [
    FC('tipo', 'Tipo', 'lista', ['pagar', 'cobrar']),
    { clave: 'corte', titulo: 'Corte', tipo: 'fecha', obligatorio: false },
  ],
  agrupaciones: null,
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
export const POR_PAGAR: RespuestaDeReporte = {
  ...VENTAS_POR_DIA,
  reporte: 'por-pagar',
  periodo: null,
  agrupar: null,
  columnas: [
    { clave: 'proveedor', titulo: 'Proveedor', tipo: 'texto' },
    { clave: 'documentos', titulo: 'Documentos', tipo: 'entero' },
    { clave: 'saldo', titulo: 'Saldo', tipo: 'importe' },
    { clave: 'porVencer', titulo: 'Por vencer', tipo: 'importe' },
    { clave: 'vencido', titulo: 'Vencido', tipo: 'importe' },
    { clave: 'diasMaximo', titulo: 'Días máximo', tipo: 'entero' },
    { clave: 'saldoAFavor', titulo: 'Saldo a favor', tipo: 'importe' },
  ],
  datos: [
    {
      proveedor: 'Proveedor Ficticio',
      documentos: 2,
      saldo: 1830.47,
      porVencer: 900.25,
      vencido: 930.22,
      diasMaximo: 12,
      saldoAFavor: 0,
    },
  ],
  totales: { registros: 1 },
  total: 1,
};
export const ANTIGUEDAD: RespuestaDeReporte = {
  ...POR_PAGAR,
  reporte: 'antiguedad',
  columnas: [
    { clave: 'tercero', titulo: 'Tercero', tipo: 'texto' },
    { clave: 'porVencer', titulo: 'Por vencer', tipo: 'importe' },
    { clave: 'rango1', titulo: 'Rango A', tipo: 'importe' },
    { clave: 'rango2', titulo: 'Rango B', tipo: 'importe' },
    { clave: 'fueraDeRango', titulo: 'Fuera de rango', tipo: 'importe' },
    { clave: 'saldo', titulo: 'Saldo', tipo: 'importe' },
  ],
  datos: [
    {
      tercero: 'Proveedor Ficticio',
      porVencer: 100.5,
      rango1: 210.25,
      rango2: 33.1,
      fueraDeRango: 7.7,
      saldo: 351.55,
    },
  ],
  totales: { registros: 1 },
};

/** Los tres reportes de traspasos de IT-475: filtros, columnas y totales copiados de `ReportesDeTraspasosDefinidos.cs`; grupo «Inventario», sin fuente de opciones para los id. */
const FILTROS_DE_PRODUCTO = [
  FC('sucursalDestinoId', 'Sucursal destino', 'id'),
  FC('conceptoId', 'Producto', 'id'),
  FC('categoriaId', 'Categoría', 'id'),
  FC('marcaId', 'Marca', 'id'),
  FC('q', 'Buscar', 'texto'),
];
const COLUMNAS_DE_PRODUCTO: ColumnaDeReporte[] = [
  { clave: 'codigo', titulo: 'Código', tipo: 'codigo' },
  { clave: 'nombre', titulo: 'Producto', tipo: 'texto' },
  { clave: 'categoria', titulo: 'Categoría', tipo: 'texto' },
  { clave: 'marca', titulo: 'Marca', tipo: 'texto' },
  { clave: 'unidad', titulo: 'Unidad', tipo: 'texto' },
];
export const DEF_TRASPASOS: DefinicionDeReporte = {
  reporte: 'traspasos',
  titulo: 'Traspasos entre sucursales',
  grupo: 'Inventario',
  tiempo: 'periodo',
  filtros: [
    ...FILTRO_PERIODO,
    FC('estado', 'Estado', 'lista', ['enviado', 'recibido_parcial', 'recibido', 'cerrado']),
    FC('sucursalDestinoId', 'Sucursal destino', 'id'),
    FC('conceptoId', 'Producto', 'id'),
  ],
  agrupaciones: null,
  totales: [
    { clave: 'traspasos', titulo: 'Traspasos', tipo: 'entero' },
    { clave: 'enviado', titulo: 'Enviado (cant.)', tipo: 'cantidad' },
    { clave: 'recibido', titulo: 'Recibido', tipo: 'cantidad' },
    { clave: 'danado', titulo: 'Dañado', tipo: 'cantidad' },
    { clave: 'diferencia', titulo: 'Diferencia', tipo: 'cantidad' },
  ],
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
export const DEF_EN_TRANSITO: DefinicionDeReporte = {
  reporte: 'en-transito',
  titulo: 'Existencias en tránsito',
  grupo: 'Inventario',
  tiempo: 'momento',
  filtros: FILTROS_DE_PRODUCTO,
  agrupaciones: null,
  totales: [
    { clave: 'productos', titulo: 'Productos', tipo: 'entero' },
    { clave: 'enTransito', titulo: 'En tránsito', tipo: 'cantidad' },
  ],
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
export const DEF_DIFERENCIAS: DefinicionDeReporte = {
  reporte: 'diferencias-traspaso',
  titulo: 'Diferencias de traspaso',
  grupo: 'Inventario',
  tiempo: 'periodo',
  filtros: [...FILTRO_PERIODO, ...FILTROS_DE_PRODUCTO],
  agrupaciones: null,
  totales: [
    { clave: 'lineas', titulo: 'Líneas', tipo: 'entero' },
    { clave: 'enviado', titulo: 'Enviado', tipo: 'cantidad' },
    { clave: 'recibido', titulo: 'Recibido', tipo: 'cantidad' },
    { clave: 'danado', titulo: 'Dañado', tipo: 'cantidad' },
    { clave: 'faltante', titulo: 'Faltante', tipo: 'cantidad' },
    { clave: 'valorFaltante', titulo: 'Valor del faltante', tipo: 'importe' },
    { clave: 'valorDanado', titulo: 'Valor dañado', tipo: 'importe' },
  ],
  formatos: ['xlsx'],
  admiteEmpresa: false,
};
const BASE_TRASPASOS: RespuestaDeReporte = {
  ...POR_PAGAR,
  periodo: { desde: '2026-12-01', hasta: '2026-12-03', zona: 'America/Mexico_City' },
};
export const TRASPASOS: RespuestaDeReporte = {
  ...BASE_TRASPASOS,
  reporte: 'traspasos',
  columnas: [
    { clave: 'folio', titulo: 'Folio', tipo: 'codigo' },
    { clave: 'origen', titulo: 'Sucursal origen', tipo: 'texto' },
    { clave: 'destino', titulo: 'Sucursal destino', tipo: 'texto' },
    { clave: 'estado', titulo: 'Estado', tipo: 'texto' },
    { clave: 'enviadoEn', titulo: 'Enviado', tipo: 'fechaHora' },
    { clave: 'enviado', titulo: 'Enviado (cant.)', tipo: 'cantidad' },
    { clave: 'recibido', titulo: 'Recibido', tipo: 'cantidad' },
    { clave: 'danado', titulo: 'Dañado', tipo: 'cantidad' },
    { clave: 'diferencia', titulo: 'Diferencia', tipo: 'cantidad' },
    { clave: 'diasEnTransito', titulo: 'Días en tránsito', tipo: 'entero' },
  ],
  datos: [
    {
      folio: 'TR-0001',
      origen: 'Matriz',
      destino: 'Norte',
      estado: 'enviado',
      enviadoEn: '2026-12-01T16:00:00Z',
      enviado: 5,
      recibido: 0,
      danado: 0,
      diferencia: 5,
      diasEnTransito: 2,
    },
  ],
  totales: { registros: 1, traspasos: 1, enviado: 5, recibido: 0, danado: 0, diferencia: 5 },
};
export const EN_TRANSITO: RespuestaDeReporte = {
  ...BASE_TRASPASOS,
  reporte: 'en-transito',
  periodo: null,
  columnas: [
    { clave: 'destino', titulo: 'Sucursal destino', tipo: 'texto' },
    ...COLUMNAS_DE_PRODUCTO,
    { clave: 'enTransito', titulo: 'En tránsito', tipo: 'cantidad' },
  ],
  datos: [
    {
      destino: 'Norte',
      codigo: 'P-0001',
      nombre: 'Pieza ficticia',
      categoria: 'Sin categoría',
      marca: 'Sin marca',
      unidad: 'PZA',
      enTransito: 5,
    },
  ],
  totales: { registros: 1, productos: 1, enTransito: 5 },
};
export const VACIO_TRASPASOS: RespuestaDeReporte = {
  ...TRASPASOS,
  datos: [],
  totales: { registros: 0, traspasos: 0, enviado: 0, recibido: 0, danado: 0, diferencia: 0 },
  total: 0,
};
/** Con costo: se manda así para probar que sin `cat.costo.consultar` la pantalla igual lo esconde. */
export const DIFERENCIAS: RespuestaDeReporte = {
  ...BASE_TRASPASOS,
  reporte: 'diferencias-traspaso',
  columnas: [
    { clave: 'folio', titulo: 'Traspaso', tipo: 'codigo' },
    { clave: 'origen', titulo: 'Sucursal origen', tipo: 'texto' },
    { clave: 'destino', titulo: 'Sucursal destino', tipo: 'texto' },
    ...COLUMNAS_DE_PRODUCTO,
    { clave: 'enviado', titulo: 'Enviado', tipo: 'cantidad' },
    { clave: 'recibido', titulo: 'Recibido', tipo: 'cantidad' },
    { clave: 'danado', titulo: 'Dañado', tipo: 'cantidad' },
    { clave: 'faltante', titulo: 'Faltante', tipo: 'cantidad' },
    { clave: 'ajusteFolio', titulo: 'Ajuste', tipo: 'codigo' },
    { clave: 'ajusteEstado', titulo: 'Estado del ajuste', tipo: 'texto' },
    { clave: 'cerradoEn', titulo: 'Cerrado', tipo: 'fechaHora' },
    { clave: 'costoEnvio', titulo: 'Costo de envío', tipo: 'costo' },
    { clave: 'valorFaltante', titulo: 'Valor del faltante', tipo: 'importe' },
    { clave: 'valorDanado', titulo: 'Valor dañado', tipo: 'importe' },
  ],
  datos: [
    {
      folio: 'TR-0002',
      origen: 'Matriz',
      destino: 'Norte',
      codigo: 'P-0001',
      nombre: 'Pieza ficticia',
      categoria: 'Sin categoría',
      marca: 'Sin marca',
      unidad: 'PZA',
      enviado: 5,
      recibido: 3,
      danado: 0,
      faltante: 2,
      ajusteFolio: 'AJ-0001',
      ajusteEstado: 'aplicado',
      cerradoEn: '2026-12-02T18:00:00Z',
      costoEnvio: 12.34,
      valorFaltante: 2417.63,
      valorDanado: 531.29,
    },
  ],
  totales: {
    registros: 1,
    lineas: 1,
    enviado: 5,
    recibido: 3,
    danado: 0,
    faltante: 2,
    valorFaltante: 2417.63,
    valorDanado: 531.29,
  },
};
