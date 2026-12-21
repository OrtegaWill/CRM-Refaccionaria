import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { asentar, boton, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { POS } from '../../pruebas/ven';
import { abrirComprobante } from './comprobante';
import { CLAVE_FORMATO_COMPROBANTE } from '@nucleo/tema/preferencia-comprobante';
import {
  ImpresionServicio,
  htmlDeImpresion,
  paginaDeComprobante,
  textoDeComprobante,
} from './impresion';
import { violacionesAxe } from '@ui/pruebas/axe';

const COMPROBANTE = {
  esCopia: false,
  empresa: { nombre: 'Empresa de prueba' },
  sucursal: { nombre: 'Sucursal de prueba' },
  documento: {
    folio: 'A-000123',
    creadoEn: '2026-12-02T10:15:00-06:00',
    cliente: { nombre: 'Público <en> general' },
    moneda: 'MXN',
    preciosConImpuesto: false,
    lineas: [
      {
        codigo: 'COD-001',
        descripcion: 'Concepto de prueba uno con un nombre bastante largo para cortar',
        cantidad: 3,
        precioAplicado: 88,
        importe: 264,
      },
    ],
    subtotal: 264,
    impuestos: 42.24,
    total: 306.24,
  },
  pagos: [
    { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 400, cambio: 93.76, referencia: null },
  ],
  saldoPorPagar: 0,
  cajero: { id: 'u', nombre: 'Cajera de prueba' },
  caja: { nombre: 'Caja de prueba' },
  leyendas: null,
};

describe('Texto del comprobante (IT-033; DEC-136: térmica de 80 mm, impresión desde el navegador)', () => {
  it('80 mm: folio, líneas, totales, pago y cambio con lo que mandó el servidor, sin costo ni margen', () => {
    const t = textoDeComprobante(COMPROBANTE as never, '80');
    expect(t).toContain('Folio: A-000123');
    expect(t).toContain('TOTAL');
    expect(t).toContain('$306.24');
    expect(t).toContain('Cambio');
    expect(t).toContain('$93.76');
    expect(t).not.toMatch(/costo|margen/i);
    expect(Math.max(...t.split('\n').map((l) => l.length))).toBeLessThanOrEqual(48);
  });

  it('58 mm es una opción: ningún renglón pasa de 32 caracteres', () => {
    const t = textoDeComprobante(COMPROBANTE as never, '58');
    expect(Math.max(...t.split('\n').map((l) => l.length))).toBeLessThanOrEqual(32);
  });

  it('una reimpresión lleva la marca de copia; sin leyendas del negocio no se inventa ninguna', () => {
    const t = textoDeComprobante({ ...COMPROBANTE, esCopia: true } as never, '80');
    expect(t).toContain('*** COPIA ***');
    expect(textoDeComprobante(COMPROBANTE as never, '80')).not.toContain('COPIA');
    expect(t.split('\n').at(-1)).toContain('$'); // termina en los totales y pagos, sin pie inventado
  });

  it('CP_POS_58: la marca de documento de prueba que manda el servidor se imprime en 58 y 80 mm, original y copia', () => {
    for (const formato of ['58', '80'] as const)
      for (const esCopia of [false, true]) {
        const c = { ...COMPROBANTE, esCopia, leyendas: ['DOCUMENTO DE PRUEBA'] };
        const ultimo = textoDeComprobante(c as never, formato)
          .split('\n')
          .at(-1);
        expect(ultimo?.trim()).toBe('DOCUMENTO DE PRUEBA');
      }
  });

  it('muestra los decimales que mande el servidor: la pantalla no redondea', () => {
    const c = {
      ...COMPROBANTE,
      documento: { ...COMPROBANTE.documento, impuestos: 42.2376, total: 306.2376 },
    };
    expect(textoDeComprobante(c as never, '80')).toContain('$306.2376');
  });

  it('el texto va escapado en la página que se imprime y trae el ancho del papel', () => {
    const html = htmlDeImpresion('<script>alert(1)</script> & más', '80');
    expect(html).not.toContain('<script>');
    expect(html).toContain('&lt;script&gt;');
    expect(html).toContain('size:80mm auto');
  });
});

describe('CP_POS_57: reembolsos de la operación y de las anteriores en el ticket', () => {
  const renglon = (descripcion: string, importe: number, deEstaOperacion?: boolean) => ({
    formaPagoId: descripcion,
    descripcion,
    importe,
    referencia: `REF-${descripcion}`,
    ...(deEstaOperacion === undefined ? {} : { deEstaOperacion }),
  });
  const con = (...reembolsos: object[]) => ({ ...COMPROBANTE, reembolsos }) as never;
  const bloque = (t: string) => {
    const filas = t.split('\n');
    const desde = filas.findIndex((l) => /^Reembolsos/.test(l));
    return filas.slice(desde).map((l) => l.trim().replace(/\s+/g, ' '));
  };

  for (const [formato, columnas] of [
    ['58', 32],
    ['80', 48],
  ] as const) {
    it(`${formato} mm: lo de la operación va primero y lo anterior bajo la marca de copia`, () => {
      const t = textoDeComprobante(
        con(
          renglon('Anterior', -11.11, false),
          renglon('Nueva con una descripción muy larga que se corta', -22.22, true),
        ),
        formato,
      );
      const filas = bloque(t);
      expect(filas[0]).toBe('Reembolsos de esta operación');
      expect(filas[1]).toMatch(/^Nueva .*-\$22\.22$/);
      expect(filas[2]).toMatch(/^Ref: REF-Nueva/);
      expect(filas.slice(3)).toEqual([
        '*** COPIA ***',
        'Otros reembolsos (COPIA)',
        'Anterior -$11.11',
        'Ref: REF-Anterior',
      ]);
      expect(Math.max(...t.split('\n').map((l) => l.length))).toBeLessThanOrEqual(columnas);
    });
  }

  it('sin reembolsos de otra operación no hay bloque de copia; en una reimpresión sigue la del encabezado', () => {
    const solo = con(renglon('Nueva', -22.22, true));
    expect(textoDeComprobante(solo, '80')).not.toContain('COPIA');
    const copia = textoDeComprobante({ ...(solo as object), esCopia: true } as never, '80');
    expect(copia.match(/COPIA/g)).toHaveLength(1);
    const dos = textoDeComprobante(
      { ...COMPROBANTE, esCopia: true, reembolsos: [renglon('Vieja', -1, false)] } as never,
      '80',
    );
    expect(dos.match(/\*\*\* COPIA \*\*\*/g)).toHaveLength(2);
  });

  it('sin la marca del servidor la plantilla no cambia', () => {
    const t = textoDeComprobante(con(renglon('Una', -11.11), renglon('Otra', -22.22)), '80');
    expect(bloque(t)).toEqual([
      'Reembolsos en caja',
      'Una -$11.11',
      'Ref: REF-Una',
      'Otra -$22.22',
      'Ref: REF-Otra',
    ]);
    expect(t).not.toContain('COPIA');
  });
});

describe('Diálogo del comprobante (IT-033; SPEC-POS-001 §5.1)', () => {
  beforeEach(() => localStorage.removeItem('plataforma.comprobante.formato'));
  afterEach(limpiar);

  it('el diálogo pide el comprobante una sola vez (copia=false la primera vez), imprime por el navegador y 80 mm es el ancho inicial', async () => {
    const impresas: string[] = [];
    const ctl = configurar([], { banderas: { venPos: true } }, [
      {
        provide: ImpresionServicio,
        useValue: { imprimir: (h: string) => (impresas.push(h), true) },
      },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false);
    await asentar({ detectChanges: () => undefined, whenStable: async () => undefined } as never);
    const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.get('copia')).toBe('false');
    expect(q.request.params.get('formato')).toBe('80');
    q.flush(COMPROBANTE);
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-papel]')?.getAttribute('data-formato')).toBe('80');
    boton(capa(), '58 mm')?.click();
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-papel]')?.getAttribute('data-formato')).toBe('58');
    ctl.expectNone((r) => r.url === `${POS}/comprobantes/doc-1`);
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    expect(impresas).toHaveLength(1);
    expect(impresas[0]).toContain('size:58mm auto');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('si no se puede imprimir lo dice y la venta sigue registrada', async () => {
    const ctl = configurar([], { banderas: { venPos: true } }, [
      { provide: ImpresionServicio, useValue: { imprimir: () => false } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', true);
    await new Promise((r) => setTimeout(r, 20));
    const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.get('copia')).toBe('true');
    q.flush(COMPROBANTE);
    await new Promise((r) => setTimeout(r, 20));
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-falla-impresion]')?.textContent).toContain(
      'La venta ya está registrada',
    );
  });

  it('un error al leerlo dice que la venta ya está registrada y permite reintentar', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false);
    await new Promise((r) => setTimeout(r, 20));
    ctl
      .expectOne((r) => r.url === `${POS}/comprobantes/doc-1`)
      .flush({}, { status: 500, statusText: 'x' });
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-error-comprobante]')?.textContent).toContain(
      'ya está registrada',
    );
  });
});

/**
 * IT-105 (SPEC-POS-001 §5.1): cada renglón cabe en el papel. jsdom no acomoda texto, así que se comprueban las tres partes
 * por separado: columnas del texto, caja medida en `ch` (columnas de la propia letra) y esas columnas dentro del área que
 * imprime la térmica (72 mm en papel de 80 y 48 mm en el de 58, a 203 puntos por pulgada).
 */
describe('Ningún renglón del comprobante se parte (IT-105; SPEC-POS-001 §5.1)', () => {
  const PAPELES = [
    { formato: '58', columnas: 32, imprimibleMm: 48 },
    { formato: '80', columnas: 48, imprimibleMm: 72 },
  ] as const;
  /** Avance de un carácter respecto al tamaño de letra: el mayor de las monoespaciadas usuales (DejaVu Sans Mono). */
  const AVANCE = 0.603;
  const LARGO = 'Nombre de prueba muy largo que no cabe en un solo renglón del papel';
  const base = {
    ...COMPROBANTE,
    esCopia: true,
    cajero: { id: 'u', nombre: LARGO },
    caja: { nombre: LARGO },
    leyendas: { nombreComercial: LARGO, aviso: LARGO, pie: LARGO },
    pagos: [
      { formaPagoId: 'X', descripcion: LARGO, importe: 9999999.99, cambio: 1.5, referencia: LARGO },
    ],
    reembolsos: [{ formaPagoId: 'X', descripcion: LARGO, importe: -9999999.99, referencia: LARGO }],
    saldoPorPagar: 9999999.99,
  };
  const sinDocumento = { ...base, documento: undefined, saldoPorPagar: 0 };
  const abono = {
    ...sinDocumento,
    abono: {
      folio: 'AB-000001',
      creadoEn: '2026-12-03T10:00:00-06:00',
      terceroNombre: LARGO,
      importe: 9999999.99,
      saldoRestanteDelCliente: 9999999.99,
      aplicaciones: [{ folio: 'A-000123', importe: 9999999.99, saldoDespues: 9999999.99 }],
    },
  };
  const anticipo = {
    ...sinDocumento,
    anticipo: {
      folio: 'AN-000001',
      creadoEn: '2026-12-03T10:00:00-06:00',
      clienteNombre: LARGO,
      moneda: 'MXN',
      importe: 9999999.99,
    },
  };
  const CASOS = [
    ['venta', base, false],
    ['abono', abono, false],
    ['anticipo', anticipo, false],
    ['reembolso', anticipo, true],
  ] as const;

  for (const { formato, columnas, imprimibleMm } of PAPELES) {
    it(`${formato} mm: venta, abono, anticipo y reembolso no pasan de ${columnas} columnas`, () => {
      for (const [nombre, c, deReembolso] of CASOS) {
        const t = textoDeComprobante(c as never, formato, deReembolso);
        for (const l of t.split('\n'))
          expect(l.length, `${nombre}: «${l}»`).toBeLessThanOrEqual(columnas);
      }
    });

    it(`${formato} mm impreso: la caja mide ${columnas} columnas y cabe en ${imprimibleMm} mm`, () => {
      const html = htmlDeImpresion('x', formato);
      const pre = /pre\{([^}]*)\}/.exec(html)?.[1] ?? '';
      expect(pre).toContain(`width:${columnas}ch`);
      expect(pre).toMatch(/padding:[\d.]+mm 0(;|$)/);
      const letra = Number(/font:([\d.]+)mm\//.exec(pre)?.[1]);
      expect(letra).toBeGreaterThan(0);
      expect(columnas * letra * AVANCE).toBeLessThanOrEqual(imprimibleMm);
    });
  }

  it('la vista previa mide en columnas de su propia letra, sin que el relleno le quite lugar', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const ref = abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false);
    await new Promise((r) => setTimeout(r, 20));
    ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`).flush(COMPROBANTE);
    await new Promise((r) => setTimeout(r, 20));
    const css = [...document.querySelectorAll('style')].map((e) => e.textContent).join('\n');
    const regla = (selector: string) =>
      new RegExp(`\\.papel${selector}[^{,]*\\{([^}]*)\\}`).exec(css)?.[1] ?? '';
    expect(regla('(?:\\[_ngcontent[^\\]]*\\])?')).toMatch(/box-sizing:\s*content-box/);
    for (const { formato, columnas } of PAPELES)
      expect(regla(`\\[data-formato=['"]?${formato}['"]?\\]`)).toMatch(
        new RegExp(`width:\\s*calc\\(${columnas}ch \\+ 1px\\)`),
      );
    ref.cerrar();
  });
});

describe('Hora del comprobante impreso en la zona del equipo (IT-278, BR-VEN-007)', () => {
  // La hora esperada es un literal y el instante se arma desde la hora local: vale en cualquier zona del ejecutor.
  const instante = new Date(2026, 11, 2, 20, 15);
  const utc = instante.toISOString().replace(/\.\d{3}Z$/, '+00:00');
  // Desfase ajeno al del equipo (tres horas más): cortar el texto falla aunque el ejecutor esté en UTC.
  const minutos = -instante.getTimezoneOffset() + 180;
  const dos = (n: number) => String(n).padStart(2, '0');
  const ajena =
    new Date(instante.getTime() + minutos * 60000).toISOString().slice(0, 19) +
    `${minutos < 0 ? '-' : '+'}${dos(Math.floor(Math.abs(minutos) / 60))}:${dos(Math.abs(minutos) % 60)}`;

  const base = { ...COMPROBANTE, documento: undefined };
  const CASOS = [
    [
      'venta',
      'Fecha',
      false,
      (f: string) => ({ ...COMPROBANTE, documento: { ...COMPROBANTE.documento, creadoEn: f } }),
    ],
    [
      'abono',
      'Fecha',
      false,
      (f: string) => ({
        ...base,
        abono: {
          folio: 'AB-000001',
          creadoEn: f,
          terceroNombre: 'Cliente de prueba',
          importe: 10,
          saldoRestanteDelCliente: 0,
          aplicaciones: [],
        },
      }),
    ],
    [
      'anticipo',
      'Recibido',
      false,
      (f: string) => ({
        ...base,
        anticipo: {
          folio: 'AN-000001',
          creadoEn: f,
          clienteNombre: 'Cliente de prueba',
          moneda: 'MXN',
          importe: 10,
        },
      }),
    ],
    [
      'reembolso',
      'Recibido',
      true,
      (f: string) => ({
        ...base,
        anticipo: {
          folio: 'AN-000001',
          creadoEn: f,
          clienteNombre: 'Cliente de prueba',
          moneda: 'MXN',
          importe: 10,
        },
      }),
    ],
  ] as const;

  for (const [nombre, rotulo, deReembolso, con] of CASOS) {
    it(`${nombre}: una fecha +00:00 o de otro desfase se imprime en la hora local`, () => {
      for (const f of [utc, ajena]) {
        const t = textoDeComprobante(con(f) as never, '80', deReembolso);
        expect(t.split('\n'), f).toContain(`${rotulo}: 2026-12-02 20:15`);
      }
    });
  }
});

const MALICIOSO = {
  ...COMPROBANTE,
  leyendas: ['Gracias <b>x</b>'],
  documento: {
    ...COMPROBANTE.documento,
    cliente: { nombre: '<script>alert(1)</script>' },
    lineas: [{ ...COMPROBANTE.documento.lineas[0], descripcion: '<img src=x onerror=1>' }],
  },
};

describe('IT-749 / DEC-294: plantillas por formato', () => {
  it('DEC-294: cada formato imprime su propio @page y su plantilla', () => {
    const c = COMPROBANTE as never;
    const carta = paginaDeComprobante(c, 'carta');
    expect(carta).toContain('@page{size:letter;margin:12mm}');
    expect(carta).toContain('<table');
    expect(carta).toContain('Descripción');
    expect(carta).toContain('$306.24');
    expect(carta).not.toContain('<pre>');
    const t80 = paginaDeComprobante(c, '80');
    expect(t80).toContain('@page{size:80mm auto;margin:0}');
    expect(t80).toContain('<pre>');
    expect(t80).not.toContain('letter');
    const t58 = paginaDeComprobante(c, '58');
    expect(t58).toContain('@page{size:58mm auto;margin:0}');
    expect(t58).not.toContain('letter');
  });

  it('DEC-294: la hoja carta escapa el texto y no trae costo ni margen', () => {
    const h = paginaDeComprobante(MALICIOSO as never, 'carta');
    expect(h).not.toContain('<script>');
    expect(h).not.toContain('<img');
    expect(h).not.toContain('<b>x');
    expect(h).toContain('&lt;script&gt;');
    expect(h).not.toMatch(/costo|margen/i);
  });

  it('DEC-294: carta cubre abono, anticipo y reembolso con sus propios datos', () => {
    const base = { ...COMPROBANTE, documento: undefined };
    const anticipo = {
      ...base,
      anticipo: {
        folio: 'AN-9',
        creadoEn: '2026-12-02T10:15:00-06:00',
        clienteNombre: 'Cliente A',
        importe: 500,
        moneda: 'MXN',
      },
    };
    expect(paginaDeComprobante(anticipo as never, 'carta')).toContain('Comprobante de anticipo');
    expect(paginaDeComprobante(anticipo as never, 'carta', true)).toContain(
      'Comprobante de reembolso',
    );
    const abono = {
      ...base,
      abono: {
        folio: 'AB-1',
        creadoEn: '2026-12-02T10:15:00-06:00',
        terceroNombre: 'Cliente B',
        importe: 100,
        saldoRestanteDelCliente: 50,
        aplicaciones: [{ folio: 'A-1', importe: 100, saldoDespues: 20 }],
      },
    };
    const h = paginaDeComprobante(abono as never, 'carta');
    expect(h).toContain('Comprobante de abono');
    expect(h).toContain('A-1');
    expect(h).toContain('$50.00');
  });
});

describe('IT-749 / DEC-294: Ticket 80 mm, Tamaño Carta y 58 mm', () => {
  beforeEach(() => localStorage.removeItem('plataforma.comprobante.formato'));
  afterEach(() => {
    localStorage.removeItem('plataforma.comprobante.formato');
    limpiar();
  });

  async function abrir(ctl: ReturnType<typeof configurar>, impresas: string[]) {
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false);
    await new Promise((r) => setTimeout(r, 20));
    ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`).flush(MALICIOSO);
    await new Promise((r) => setTimeout(r, 20));
    return impresas;
  }
  const proveedor = (impresas: string[]) => [
    { provide: ImpresionServicio, useValue: { imprimir: (h: string) => (impresas.push(h), true) } },
  ];

  it('DEC-294: el selector ofrece las tres etiquetas; carta se ve en un marco con la misma página que se imprime', async () => {
    const impresas: string[] = [];
    const ctl = configurar([], { banderas: { venPos: true } }, proveedor(impresas));
    await abrir(ctl, impresas);
    for (const t of ['Ticket 80 mm', 'Tamaño Carta', '58 mm'])
      expect(boton(capa(), t)).toBeTruthy();
    expect(await violacionesAxe(capa())).toEqual([]); // axe no entra a marcos en jsdom: carta se revisa después, con título propio
    boton(capa(), 'Tamaño Carta')?.click();
    await new Promise((r) => setTimeout(r, 20));
    const marco = capa().querySelector('iframe[data-papel]') as HTMLIFrameElement;
    expect(marco.getAttribute('data-formato')).toBe('carta');
    expect(capa().querySelector('pre.papel')).toBeNull();
    expect(marco.srcdoc).toContain('@page{size:letter;margin:12mm}');
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    expect(impresas).toHaveLength(1);
    expect(impresas[0]).toBe(marco.srcdoc);
  });

  it('DEC-294: 58 y 80 imprimen su @page y la elección no repite la petición al servidor', async () => {
    const impresas: string[] = [];
    const ctl = configurar([], { banderas: { venPos: true } }, proveedor(impresas));
    await abrir(ctl, impresas);
    boton(capa(), '58 mm')?.click();
    await new Promise((r) => setTimeout(r, 20));
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    boton(capa(), 'Ticket 80 mm')?.click();
    await new Promise((r) => setTimeout(r, 20));
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    expect(impresas[0]).toContain('size:58mm auto');
    expect(impresas[1]).toContain('size:80mm auto');
    ctl.expectNone((r) => r.url === `${POS}/comprobantes/doc-1`);
  });

  it('DEC-294: la preferencia se guarda por equipo y se aplica al reabrir; el servidor sigue recibiendo 58 u 80', async () => {
    const impresas: string[] = [];
    const ctl = configurar([], { banderas: { venPos: true } }, proveedor(impresas));
    await abrir(ctl, impresas);
    boton(capa(), 'Tamaño Carta')?.click();
    await new Promise((r) => setTimeout(r, 20));
    expect(localStorage.getItem(CLAVE_FORMATO_COMPROBANTE)).toBe('carta');
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-2', true);
    await new Promise((r) => setTimeout(r, 20));
    const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-2`);
    expect(q.request.params.get('formato')).toBe('80');
    q.flush(MALICIOSO);
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-papel]')?.getAttribute('data-formato')).toBe('carta');
  });

  it('DEC-294: si el almacenamiento falla no se rompe', async () => {
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('lleno');
    });
    const impresas: string[] = [];
    const ctl = configurar([], { banderas: { venPos: true } }, proveedor(impresas));
    await abrir(ctl, impresas);
    boton(capa(), 'Tamaño Carta')?.click();
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-papel]')?.getAttribute('data-formato')).toBe('carta');
    espia.mockRestore();
  });
});

describe('IT-754 / DEC-296 punto 1, DEC-297: la unidad del documento en el comprobante', () => {
  const conUnidad = (unidad?: { identificador: string; descripcion: string }) =>
    ({ ...COMPROBANTE, documento: { ...COMPROBANTE.documento, unidad } }) as never;
  const U = { identificador: 'U-01', descripcion: 'Tractocamión azul' };

  it('BR-VEN-007: 80 y 58 mm llevan en cada línea el texto de la unidad y ningún renglón pasa del ancho', () => {
    for (const [formato, ancho] of [
      ['80', 48],
      ['58', 32],
    ] as const) {
      const t = textoDeComprobante(conUnidad(U), formato);
      expect(t.split('\n').join(' '), formato).toContain('— Unidad: U-01, Tractocamión azul');
      for (const f of t.split('\n')) expect(f.length, f).toBeLessThanOrEqual(ancho);
    }
  });

  it('BR-VEN-007: Carta lleva la unidad en cada partida (vista previa e impresión usan la misma página)', () => {
    const h = paginaDeComprobante(conUnidad(U), 'carta');
    expect(h).toContain('— Unidad: U-01, Tractocamión azul</td>');
  });

  it('BR-VEN-007: sin unidad el texto de cada formato es idéntico al de hoy', () => {
    for (const f of ['58', '80'] as const) {
      const t = textoDeComprobante(conUnidad(undefined), f);
      expect(t).not.toContain('Unidad:');
      expect(t).toBe(textoDeComprobante(COMPROBANTE as never, f));
    }
    expect(paginaDeComprobante(conUnidad(undefined), 'carta')).not.toContain('Unidad:');
  });

  it('BR-VEN-007: la unidad con script y & va escapada en Carta y en el pre', () => {
    const mal = conUnidad({ identificador: 'U-01', descripcion: '<script>x</script> & Cía' });
    const carta = paginaDeComprobante(mal, 'carta');
    expect(carta).not.toContain('<script>');
    expect(carta).toContain('&lt;script&gt;x&lt;/script&gt; &amp; Cía');
    const pre = paginaDeComprobante(mal, '80');
    expect(pre).not.toContain('<script>');
    expect(pre).toContain('&lt;script&gt;');
  });

  it('BR-VEN-007: unidad sin descripción no deja coma colgante', () => {
    const sin = conUnidad({ identificador: 'U-01', descripcion: '' });
    expect(textoDeComprobante(sin, '80').split('\n').join(' ')).toContain('— Unidad: U-01');
    expect(textoDeComprobante(sin, '80')).not.toContain('U-01,');
    expect(paginaDeComprobante(sin, 'carta')).not.toContain('U-01,');
  });
});
