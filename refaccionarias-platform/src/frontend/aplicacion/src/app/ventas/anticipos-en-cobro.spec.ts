import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import {
  asentar,
  boton,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  PERMISOS_DE_VENTA,
  POS,
  TURNO_ABIERTO,
  VEN,
  configurarVen,
  pulsar,
  responderCalculos,
  responderFormas,
} from '../../pruebas/ven';
import { Pendientes } from './pendientes';
import { VentaMostrador } from './venta-mostrador';

const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };
const BANDERAS = { banderas: { venPos: true, core002: true, anticipos: true } };
const URL_PENDIENTES = `${POS}/pendientes-cobro?pagina=1&tamano=50`;
const DOC = {
  documentoTipo: 'ven.documento',
  documentoId: 'doc-1',
  folio: 'A-000777',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-2', nombre: 'Vendedor de prueba' },
  total: 500,
  saldoPorPagar: 500,
  creadoEn: '2026-12-02T09:30:00-06:00',
  origenTipo: 'ven.documento',
};
const ANTICIPO = {
  id: 'an-1',
  folio: 'AN-000001',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  importe: 300,
  aplicado: 0,
  devuelto: 0,
  saldo: 300,
  estado: 'vigente',
  moneda: 'MXN',
  version: 2,
  creadoEn: '2026-12-03T10:00:00-06:00',
};

const clic = async (f: ComponentFixture<unknown>, selector: string, raiz: Element = capa()) => {
  (raiz.querySelector(selector) as HTMLButtonElement).click();
  await asentar(f);
};

describe('IT-102 SPEC-VEN-003 §5.1 T7: anticipos al cobrar, y a medias queda pendiente', () => {
  let anterior: Pestana;
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    usarPestana(anterior);
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function pendientes() {
    const ctl = configurarVen([], BANDERAS);
    await conSesion(ctl, permisos('pos.cobro.registrar', 'ven.anticipo.recibir'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(URL_PENDIENTES).flush(pagina([DOC]));
    await asentar(f);
    const cobrar = async () => {
      boton(f.nativeElement as HTMLElement, 'Cobrar A-000777')?.click();
      await asentar(f);
    };
    return { f, ctl, cobrar };
  }

  async function leerDialogo(
    m: { f: ComponentFixture<unknown>; ctl: ReturnType<typeof configurarVen> },
    documentoId: string,
    saldoPorPagar: number,
  ) {
    m.ctl.expectOne(`${VEN}/documentos/${documentoId}`).flush({
      id: documentoId,
      folio: 'A-000777',
      estado: 'confirmado',
      saldoPorPagar,
      moneda: 'MXN',
      version: 4,
      lineas: [],
    });
    m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(m.f);
  }

  async function aplicar(m: {
    f: ComponentFixture<unknown>;
    ctl: ReturnType<typeof configurarVen>;
  }) {
    const dialogo = capa().querySelector('app-aplicar-anticipo-dialogo') as HTMLElement;
    (dialogo.querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    (document.querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    await clic(m.f, '[data-aplicar]');
    return m.ctl.expectOne(`${VEN}/anticipos/an-1/aplicar`);
  }

  it('pendientes: aplicado una parte, se cobra solo lo que dice el servidor que falta', async () => {
    const m = await pendientes();
    await m.cobrar();
    m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(m.f);
    await leerDialogo(m, 'doc-1', 500);
    (await aplicar(m)).flush({
      anticipoId: 'an-1',
      documentoId: 'doc-1',
      aplicado: 300,
      saldoAnticipo: 0,
      saldoPorPagar: 200,
      pagado: false,
      version: 3,
    });
    await asentar(m.f);
    await leerDialogo(m, 'doc-1', 200);
    await clic(m.f, '[data-cobrar-resto]');
    responderFormas(m.ctl);
    await asentar(m.f);
    const efectivo = capa().querySelector('[data-forma="EFE"] input') as HTMLInputElement;
    if (efectivo.value === '') escribir(efectivo, '200');
    await asentar(m.f);
    (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect(q.request.body.pagos.map((p: { importe: number }) => p.importe)).toEqual([200]);
    expect(capa().textContent).toContain('$200.00');
    expect(capa().textContent).not.toContain('$500.00');
    // Se contesta: un envío sin respuesta sigue «en el aire» para las demás pruebas del mismo proceso (IT-192).
    q.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
  });

  it('pendientes: sin respuesta al aplicar y al dejarlo, no se cobra; al volver a cobrar sigue bloqueado', async () => {
    const m = await pendientes();
    await m.cobrar();
    m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(m.f);
    await leerDialogo(m, 'doc-1', 500);
    (await aplicar(m)).error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    await clic(m.f, '[data-dejar]');
    expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
    m.ctl.expectOne(URL_PENDIENTES).flush(pagina([DOC]));
    await asentar(m.f);
    // Con algo sin confirmar se abre el diálogo aunque no se haya consultado la lista de anticipos.
    await m.cobrar();
    m.ctl.expectOne(`${VEN}/anticipos/an-1`).error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    await leerDialogo(m, 'doc-1', 500);
    expect((capa().querySelector('[data-cobrar-resto]') as HTMLButtonElement).disabled).toBe(true);
    await clic(m.f, '[data-dejar]');
    expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
    m.ctl.expectNone(`${POS}/cobros`);
    m.ctl.expectNone(`${VEN}/anticipos/an-1/aplicar`);
  });

  async function mostrador() {
    const ctl = configurarVen([], BANDERAS);
    await conSesion(ctl, permisos(...PERMISOS_DE_VENTA, 'ven.anticipo.recibir'));
    const f = TestBed.createComponent(VentaMostrador);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const campo = el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(campo, 'COD-001');
    pulsar('Enter', campo);
    await asentar(f);
    responderCalculos(ctl);
    await asentar(f);
    (
      f.componentInstance as unknown as { carrito: { fijarCliente(c: unknown): void } }
    ).carrito.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    await asentar(f);
    responderCalculos(ctl);
    await asentar(f);
    await clic(f, '[data-con-anticipo]', el);
    const confirmar = ctl.expectOne(`${VEN}/documentos`);
    expect(confirmar.request.body.pagos).toBeUndefined();
    const documentoId = confirmar.request.body.documentoId as string;
    confirmar.flush({
      id: documentoId,
      folio: 'A-000500',
      estado: 'confirmado',
      moneda: 'MXN',
      total: 116,
      saldoPorPagar: 116,
      cambio: 0,
      lineas: [],
      version: 1,
    });
    await asentar(f);
    return { f, ctl, el, documentoId };
  }

  it('mostrador: se confirma pendiente, se aplica una parte y se cobra solo el resto de ese documento', async () => {
    const m = await mostrador();
    await leerDialogo(m, m.documentoId, 116);
    (await aplicar(m)).flush({
      anticipoId: 'an-1',
      documentoId: m.documentoId,
      aplicado: 100,
      saldoAnticipo: 200,
      saldoPorPagar: 16,
      pagado: false,
      version: 3,
    });
    await asentar(m.f);
    await leerDialogo(m, m.documentoId, 16);
    await clic(m.f, '[data-cobrar-resto]');
    responderFormas(m.ctl);
    await asentar(m.f);
    const efectivo = capa().querySelector('[data-forma="EFE"] input') as HTMLInputElement;
    if (efectivo.value === '') escribir(efectivo, '16');
    await asentar(m.f);
    (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect(q.request.body.documentoId).toBe(m.documentoId);
    expect(q.request.body.pagos.map((p: { importe: number }) => p.importe)).toEqual([16]);
    m.ctl.expectNone(`${VEN}/documentos`);
    m.ctl.expectNone(`${POS}/ventas`);
  });

  it('mostrador: se confirma pendiente y, si la aplicación se rechaza y se deja, no hay cobro', async () => {
    const m = await mostrador();
    const { f, ctl, el, documentoId } = m;
    await leerDialogo(m, documentoId, 116);
    (await aplicar(m)).flush(
      { codigo: 'ven.anticipo.sin_saldo' },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    await leerDialogo(m, documentoId, 116);
    expect(capa().querySelector('[data-error-anticipo]')).not.toBeNull();
    await clic(f, '[data-dejar]');
    expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
    ctl.expectNone(`${POS}/cobros`);
    ctl.expectNone(`${POS}/ventas`);
    expect(el.querySelector('[data-ultima-venta]')?.textContent).toContain('A-000500');
  });

  const DE_OTRO = { ...ANTICIPO, origen: { tipo: 'zzz.entidad', id: 'o-9' } };
  const documento = {
    id: 'doc-1',
    folio: 'A-000777',
    estado: 'confirmado',
    saldoPorPagar: 500,
    moneda: 'MXN',
    version: 4,
    lineas: [],
  };

  it('SPEC-VEN-003 §5.1: si todos los anticipos son de otro origen no se ofrecen y se cobra completo', async () => {
    const m = await pendientes();
    await m.cobrar();
    m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([DE_OTRO]));
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(documento);
    await asentar(m.f);
    expect(capa().querySelector('app-aplicar-anticipo-dialogo')).toBeNull();
    expect(capa().querySelector('app-cobro-dialogo')).not.toBeNull();
    responderFormas(m.ctl);
  });

  it('SPEC-VEN-003 §5.1: en el selector solo van los anticipos sin origen o del origen del documento', async () => {
    const m = await pendientes();
    await m.cobrar();
    const lista = [
      { ...DE_OTRO, id: 'an-9', folio: 'AN-000009' },
      { ...DE_OTRO, id: 'an-8', folio: 'AN-000008', origen: { tipo: 'zzz.entidad', id: 'o-1' } },
      ANTICIPO,
    ];
    m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina(lista));
    await asentar(m.f);
    m.ctl
      .expectOne(`${VEN}/documentos/doc-1`)
      .flush({ ...documento, origen: { tipo: 'zzz.entidad', id: 'o-1' } });
    m.ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina(lista));
    await asentar(m.f);
    (capa().querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    const opciones = [...document.querySelectorAll('[role="option"]')].map((o) => o.textContent);
    expect(opciones.join('|')).toContain('AN-000001');
    expect(opciones.join('|')).toContain('AN-000008');
    expect(opciones.join('|')).not.toContain('AN-000009');
  });
});
