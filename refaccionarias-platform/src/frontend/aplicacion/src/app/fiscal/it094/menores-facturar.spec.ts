import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  API,
  asentar,
  boton,
  capa,
  componenteDe,
  conSesion,
  configurar,
  limpiar,
} from '../../../pruebas/aplicacion';
import { permisos } from '../../../pruebas/ter-cat';
import { EstadoFiscal } from '../estado-fiscal';

// Menores de IT-091 (revisión, SPEC-FIS-001 §6.1 P2). Datos inventados: ninguna clave es del SAT.
const F = `${API}/fis`;
const TODOS = ['fis.factura.emitir', 'fis.comprobante.consultar', 'ven.venta.crear'];
const encendida = { banderas: { fis: true } };

const LISTA = {
  lista: true,
  faltantes: [],
  ambiente: 'pruebas',
  cola: { detenida: false, pendientes: 0, porConfirmar: 0 },
};
const VENTA = {
  id: 'd-1',
  folio: 'V-001',
  estado: 'confirmado',
  cliente: { id: 't-1', nombre: 'Cliente ficticio' },
  vendedor: { id: 'u-1', nombre: 'Vendedor ficticio' },
  moneda: 'MXN',
  total: 2417.63,
  saldoPorPagar: 0,
  aCredito: false,
  lineas: [],
  version: 4,
};
const RECEPTOR = {
  terceroId: 't-1',
  rfc: 'AAA010101AAA',
  nombre: 'CLIENTE FICTICIO',
  regimenFiscal: 'R-1',
  codigoPostal: '00000',
  usoHabitual: 'U-1',
  version: 7,
};

@Component({
  imports: [EstadoFiscal],
  template: `<app-estado-fiscal documentoId="d-1" [facturable]="facturable()" />`,
})
class Anfitrion {
  readonly facturable = signal(true);
}

async function montar() {
  const ctl = configurar([], encendida);
  await conSesion(ctl, permisos(...TODOS));
  const f = TestBed.createComponent(Anfitrion);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const ver = () => asentar(f);
  return { f, ctl, el, ver };
}

type Montaje = Awaited<ReturnType<typeof montar>>;

const estado = (m: Montaje, cuerpo: object = { documentoId: 'd-1', amparado: false }) =>
  m.ctl.expectOne(`${F}/documentos/d-1`).flush(cuerpo);

async function abrir(m: Montaje) {
  estado(m);
  await m.ver();
  boton(m.el, 'Facturar')!.click();
  await m.ver();
  m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
  m.ctl.expectOne(`${API}/ven/documentos/d-1`).flush(VENTA);
  await m.ver();
  m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
  await m.ver();
}

async function enviar(m: Montaje) {
  boton(capa(), 'Facturar')!.click();
  await m.ver();
  return m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes` });
}

const texto = (selector: string) => capa().querySelector(selector)?.textContent ?? '';

describe('IT-094: menores de las pantallas de facturar', () => {
  afterEach(limpiar);

  it('BR-FIS-005: el impuesto sin clave se dice por su clave, no como texto crudo', async () => {
    const m = await montar();
    await abrir(m);
    (await enviar(m)).flush(
      {
        codigo: 'BR-FIS-005',
        lineas: [{ linea: 2, codigo: 'COD-002', faltan: ['impuesto:IVA'] }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(texto('[data-detalles]')).toContain('Línea 2 (COD-002): falta impuesto «IVA».');
    expect(texto('[data-detalles]')).not.toContain('impuesto:IVA');
  });

  it('IT-091 foco: tras facturar, el foco pasa a «Ver factura» y no se pierde', async () => {
    const m = await montar();
    estado(m);
    await m.ver();
    boton(m.el, 'Facturar')!.focus();
    componenteDe<{ releer(): void }>(m.el.querySelector('app-estado-fiscal')!).releer();
    m.ctl.expectOne(`${F}/documentos/d-1`).flush({
      documentoId: 'd-1',
      amparado: true,
      comprobanteId: 'f-1',
      tipo: 'ingreso',
      estado: 'timbrado',
      uuid: '00000000-0000-0000-0000-0000000000aa',
    });
    await m.ver();
    expect(m.el.querySelector('[data-facturar-venta]')).toBeNull();
    expect(document.activeElement).toBe(m.el.querySelector('[data-ver-factura]'));
  });
});
