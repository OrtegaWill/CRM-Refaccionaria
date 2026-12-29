import type { Comprobante } from '@nucleo/pos';
import { cuerpoDeCarta } from './comprobante-carta';
import { textoDeComprobante } from './impresion';

/**
 * Literal copiado de lo que devuelve `GET /pos/comprobantes/{abonoId}` (`ComprobanteDto` del servidor) para un abono: sin
 * `documento`, con `abono` y el nombre del cliente de ese momento (IT-049, SPEC-POS-001 §5.1, SPEC-FIN-001 §5.1).
 */
const DEL_SERVIDOR = {
  esCopia: false,
  formato: '58',
  empresa: { nombre: 'Empresa de prueba', identificadorFiscal: 'XXX010101XXX' },
  sucursal: { codigo: 'S1', nombre: 'Sucursal de prueba' },
  pagos: [
    { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 700, cambio: 100, referencia: null },
  ],
  saldoPorPagar: 0,
  cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
  caja: { clave: 'C1', nombre: 'Caja de prueba' },
  leyendas: [],
  abono: {
    id: 'ab-1',
    folio: 'AB-000007',
    creadoEn: '2026-12-02T10:15:00-06:00',
    terceroId: 't-1',
    terceroNombre: 'Refaccionaria de prueba',
    importe: 600,
    cambio: 100,
    aplicaciones: [
      { documentoPorCobrarId: 'd-1', folio: 'A-000010', importe: 600, saldoDespues: 150.5 },
    ],
    saldoRestanteDelCliente: 150.5,
  },
} as unknown as Comprobante;

describe('Comprobante de un abono por caja (IT-049, SPEC-POS-001 §5.1)', () => {
  it('lleva el nombre del cliente, a qué se aplicó, el cambio y el saldo que le queda, sin documento de venta', () => {
    const t = textoDeComprobante(DEL_SERVIDOR, '58');
    expect(t).toContain('Cliente: Refaccionaria de prueba');
    expect(t).toContain('AB-000007');
    expect(t).toContain('Abono a A-000010');
    expect(t).toContain('$150.50');
    expect(t).toContain('Cambio');
    expect(t).not.toMatch(/Subtotal|Impuestos|TOTAL/);
  });

  /** El texto de hoy (antes de IT-1246) para ese literal, sin la fecha, que depende de la zona del equipo. */
  const DE_HOY = [
    '       Empresa de prueba',
    '       Sucursal de prueba',
    '--------------------------------',
    '      COMPROBANTE DE ABONO',
    'Folio: AB-000007',
    'Cliente: Refaccionaria de prueba',
    'Atendió: Cajera de prueba',
    'Caja: Caja de prueba',
    '--------------------------------',
    'Abono a A-000010         $600.00',
    '  Saldo del documento    $150.50',
    'ABONO                    $600.00',
    '--------------------------------',
    'Efectivo                 $700.00',
    '  Cambio                 $100.00',
    'Saldo del cliente        $150.50',
  ];
  const sinFecha = (t: string) => t.split('\n').filter((l) => !l.startsWith('Fecha: '));

  it('IT-1246: un abono sin descuento sale idéntico a hoy, con `descuento` ausente, nulo o en cero por documento', () => {
    const a = (DEL_SERVIDOR as unknown as { abono: Record<string, unknown> }).abono;
    for (const abono of [
      a,
      { ...a, descuento: null },
      {
        ...a,
        aplicaciones: [
          {
            documentoPorCobrarId: 'd-1',
            folio: 'A-000010',
            importe: 600,
            saldoDespues: 150.5,
            descuento: 0,
          },
        ],
      },
    ])
      expect(
        sinFecha(textoDeComprobante({ ...DEL_SERVIDOR, abono } as unknown as Comprobante, '58')),
      ).toEqual(DE_HOY);
  });

  /** SPEC-FIN-001 §15.3: 500.00 y 300.00 liquidados con `monto` 100.00; se cobraron 700.00 con 800.00 en efectivo. */
  const CON_DESCUENTO = {
    ...DEL_SERVIDOR,
    pagos: [
      { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 800, cambio: 100, referencia: null },
    ],
    abono: {
      ...(DEL_SERVIDOR as unknown as { abono: object }).abono,
      importe: 700,
      aplicaciones: [
        {
          documentoPorCobrarId: 'd-1',
          folio: 'A-000010',
          importe: 437.5,
          saldoDespues: 0,
          descuento: 62.5,
        },
        {
          documentoPorCobrarId: 'd-2',
          folio: 'A-000011',
          importe: 262.5,
          saldoDespues: 0,
          descuento: 37.5,
        },
      ],
      saldoRestanteDelCliente: 0,
      descuento: {
        tipo: 'monto',
        valor: 100,
        importe: 100,
        saldoTotal: 800,
        autorizacionId: 'au-1',
      },
    },
  } as unknown as Comprobante;

  for (const formato of ['58', '80'] as const)
    it(`IT-1246 (${formato} mm): con descuento lleva el renglón «Descuento por liquidación» aparte; «ABONO» es solo lo cobrado`, () => {
      const filas = textoDeComprobante(CON_DESCUENTO, formato).split('\n');
      const abono = filas.find((l) => l.startsWith('ABONO'));
      expect(abono).toMatch(/\$700\.00$/);
      const i = filas.findIndex((l) => l.startsWith('Descuento por liquidación'));
      expect(i).toBeGreaterThan(filas.indexOf(abono!));
      // La etiqueta sale completa; la cifra, en su renglón o en el siguiente si no cabe.
      expect(`${filas[i]} ${filas[i + 1]}`).toMatch(/^Descuento por liquidación\b.*\$100\.00/);
      expect(filas.every((l) => l.length <= (formato === '58' ? 32 : 48))).toBe(true);
      expect(filas.join('\n')).not.toContain('$800.00 ');
      expect(
        filas.filter((l) => l.includes('Saldo del documento')).every((l) => l.endsWith('$0.00')),
      ).toBe(true);
    });

  /**
   * Revisión de IT-1246: 0.03, 50.00 y 50.00 liquidados con `monto` 99.00. `RepartirDescuento` de IT-1245 da 0.03, 49.49 y
   * 49.48 de descuento: el más antiguo se liquida todo con descuento y no recibe dinero. Se cobran 1.03 con 2.00 en efectivo.
   */
  const UNO_SIN_DINERO = {
    ...DEL_SERVIDOR,
    pagos: [
      { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 2, cambio: 0.97, referencia: null },
    ],
    abono: {
      ...(DEL_SERVIDOR as unknown as { abono: object }).abono,
      importe: 1.03,
      cambio: 0.97,
      aplicaciones: [
        {
          documentoPorCobrarId: 'd-1',
          folio: 'A-000301',
          importe: 0,
          saldoDespues: 0,
          descuento: 0.03,
        },
        {
          documentoPorCobrarId: 'd-2',
          folio: 'A-000302',
          importe: 0.51,
          saldoDespues: 0,
          descuento: 49.49,
        },
        {
          documentoPorCobrarId: 'd-3',
          folio: 'A-000303',
          importe: 0.52,
          saldoDespues: 0,
          descuento: 49.48,
        },
      ],
      saldoRestanteDelCliente: 0,
      descuento: {
        tipo: 'monto',
        valor: 99,
        importe: 99,
        saldoTotal: 100.03,
        autorizacionId: 'au-1',
      },
    },
  } as unknown as Comprobante;

  for (const formato of ['58', '80'] as const)
    it(`IT-1246, revisión (${formato} mm): el documento que cubre solo el descuento sale con 0.00 de dinero; «ABONO» es 1.03`, () => {
      const n = formato === '58' ? 32 : 48;
      const filas = textoDeComprobante(UNO_SIN_DINERO, formato).split('\n');
      const linea = (izq: string, der: string) =>
        izq + ' '.repeat(n - izq.length - der.length) + der;
      const i = filas.indexOf(linea('Abono a A-000301', '$0.00'));
      expect(i).toBeGreaterThan(-1);
      expect(filas.slice(i, i + 6)).toEqual([
        linea('Abono a A-000301', '$0.00'),
        linea('  Saldo del documento', '$0.00'),
        linea('Abono a A-000302', '$0.51'),
        linea('  Saldo del documento', '$0.00'),
        linea('Abono a A-000303', '$0.52'),
        linea('  Saldo del documento', '$0.00'),
      ]);
      expect(filas[i + 6]).toBe(linea('ABONO', '$1.03'));
      const d = filas.findIndex((l) => l.startsWith('Descuento por liquidación'));
      expect(d).toBe(i + 7);
      // «$99.00» cabe junto a la etiqueta también en 58 mm (25 + 1 + 6 = 32).
      expect(filas[d]).toBe(linea('Descuento por liquidación', '$99.00'));
      expect(filas).toContain(linea('Saldo del cliente', '$0.00'));
      expect(filas.every((l) => l.length <= n)).toBe(true);
    });

  /** P-DL-2 (confirmado por Ortega): por porcentaje, el porcentaje entre paréntesis; por monto, solo el importe. */
  const conDescuento = (descuento: object, importe: number) =>
    ({
      ...CON_DESCUENTO,
      abono: { ...(CON_DESCUENTO as unknown as { abono: object }).abono, importe, descuento },
    }) as unknown as Comprobante;
  /** 15 % de 800.00 = 120.00; se cobran 680.00. */
  const POR_CIENTO = conDescuento(
    { tipo: 'porcentaje', valor: 15, importe: 120, saldoTotal: 800, autorizacionId: 'au-1' },
    680,
  );
  /** 12.5 % de 850.00 = 106.25 (con decimales, la etiqueta no cabe sola en 58 mm). */
  const POR_CIENTO_CON_DECIMALES = conDescuento(
    { tipo: 'porcentaje', valor: 12.5, importe: 106.25, saldoTotal: 850, autorizacionId: 'au-1' },
    743.75,
  );
  const renglon = (izq: string, der: string, n: number) =>
    izq + ' '.repeat(n - izq.length - der.length) + der;

  it('IT-1246, P-DL-2 (80 mm): por porcentaje, «Descuento por liquidación (15 %)» con el importe en el mismo renglón', () => {
    const filas = textoDeComprobante(POR_CIENTO, '80').split('\n');
    const i = filas.indexOf(renglon('ABONO', '$680.00', 48));
    expect(i).toBeGreaterThan(-1);
    expect(filas[i + 1]).toBe(renglon('Descuento por liquidación (15 %)', '$120.00', 48));
  });

  it('IT-1246, P-DL-2 (58 mm): por porcentaje, la etiqueta con el porcentaje en su renglón y la cifra debajo', () => {
    const filas = textoDeComprobante(POR_CIENTO, '58').split('\n');
    const i = filas.indexOf(renglon('ABONO', '$680.00', 32));
    expect(filas.slice(i + 1, i + 3)).toEqual([
      'Descuento por liquidación (15 %)',
      renglon('', '$120.00', 32),
    ]);
    expect(filas.every((l) => l.length <= 32)).toBe(true);
  });

  it('IT-1246, P-DL-2 (58 mm): un porcentaje con decimales baja entero al renglón de la cifra, sin cortarse', () => {
    const filas = textoDeComprobante(POR_CIENTO_CON_DECIMALES, '58').split('\n');
    const i = filas.indexOf(renglon('ABONO', '$743.75', 32));
    expect(filas.slice(i + 1, i + 3)).toEqual([
      'Descuento por liquidación',
      renglon('(12.5 %)', '$106.25', 32),
    ]);
    expect(filas.every((l) => l.length <= 32)).toBe(true);
    expect(textoDeComprobante(POR_CIENTO_CON_DECIMALES, '80').split('\n')).toContain(
      renglon('Descuento por liquidación (12.5 %)', '$106.25', 48),
    );
  });

  for (const [formato, n] of [
    ['58', 32],
    ['80', 48],
  ] as const)
    it(`IT-1246, P-DL-2 (${formato} mm): por monto, solo «Descuento por liquidación» y el importe, sin porcentaje`, () => {
      const t = textoDeComprobante(CON_DESCUENTO, formato);
      const filas = t.split('\n');
      const i = filas.indexOf(renglon('ABONO', '$700.00', n));
      expect(filas.slice(i + 1, i + 3)).toEqual(
        formato === '58'
          ? ['Descuento por liquidación', renglon('', '$100.00', n)]
          : [renglon('Descuento por liquidación', '$100.00', n), filas[i + 2]],
      );
      expect(t).not.toContain('%');
    });

  describe('hoja carta (IT-1246)', () => {
    const carta = (c: Comprobante) => cuerpoDeCarta(c, false, { arriba: [], abajo: [] });
    const totales = (h: string) =>
      /<table class="totales" aria-label="Total del abono">.*?<\/table>/.exec(h)?.[0];

    it('por porcentaje: renglón «Descuento por liquidación (15 %)» entre «ABONO» (solo lo cobrado) y «Saldo del cliente»', () => {
      expect(totales(carta(POR_CIENTO))).toBe(
        '<table class="totales" aria-label="Total del abono"><tbody>' +
          '<tr class="total"><td>ABONO</td><td class="num">$680.00</td></tr>' +
          '<tr><td>Descuento por liquidación (15 %)</td><td class="num">$120.00</td></tr>' +
          '<tr><td>Saldo del cliente</td><td class="num">$0.00</td></tr></tbody></table>',
      );
    });

    it('por monto: renglón «Descuento por liquidación» con el importe, sin porcentaje', () => {
      const h = carta(CON_DESCUENTO);
      expect(totales(h)).toBe(
        '<table class="totales" aria-label="Total del abono"><tbody>' +
          '<tr class="total"><td>ABONO</td><td class="num">$700.00</td></tr>' +
          '<tr><td>Descuento por liquidación</td><td class="num">$100.00</td></tr>' +
          '<tr><td>Saldo del cliente</td><td class="num">$0.00</td></tr></tbody></table>',
      );
      expect(h).not.toContain('%');
    });

    it('sin descuento (ausente, nulo o en cero por documento) la hoja sale idéntica a hoy', () => {
      const a = (DEL_SERVIDOR as unknown as { abono: Record<string, unknown> }).abono;
      const hoy = carta(DEL_SERVIDOR);
      // El renglón de totales tal como lo arma `main` antes de IT-1246.
      expect(totales(hoy)).toBe(
        '<table class="totales" aria-label="Total del abono"><tbody>' +
          '<tr class="total"><td>ABONO</td><td class="num">$600.00</td></tr>' +
          '<tr><td>Saldo del cliente</td><td class="num">$150.50</td></tr></tbody></table>',
      );
      expect(hoy).not.toContain('Descuento');
      for (const abono of [
        { ...a, descuento: null },
        {
          ...a,
          aplicaciones: [
            {
              documentoPorCobrarId: 'd-1',
              folio: 'A-000010',
              importe: 600,
              saldoDespues: 150.5,
              descuento: 0,
            },
          ],
        },
      ])
        expect(carta({ ...DEL_SERVIDOR, abono } as unknown as Comprobante)).toBe(hoy);
    });
  });

  it('no se cae si el servidor no manda documento ni abono', () => {
    const vacio = { ...DEL_SERVIDOR, abono: undefined } as Comprobante;
    expect(() => textoDeComprobante(vacio, '58')).not.toThrow();
  });
});
