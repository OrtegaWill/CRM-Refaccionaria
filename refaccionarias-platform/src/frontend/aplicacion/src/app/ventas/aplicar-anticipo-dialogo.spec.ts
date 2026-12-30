import type { HttpTestingController } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  campoPorEtiqueta,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { VEN } from '../../pruebas/ven';
import { AplicarAnticipoDialogo } from './aplicar-anticipo-dialogo';

@Component({ selector: 'app-anfitrion-de-prueba', template: '' })
class Anfitrion {}

const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };
const DOCUMENTO = {
  id: 'doc-1',
  folio: 'VM-000001',
  estado: 'confirmado',
  saldoPorPagar: 300,
  moneda: 'MXN',
  version: 4,
  lineas: [],
};
const ANTICIPO = {
  id: 'an-1',
  folio: 'AN-000001',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  importe: 500,
  aplicado: 0,
  devuelto: 0,
  saldo: 500,
  estado: 'vigente',
  moneda: 'MXN',
  version: 2,
  creadoEn: '2026-12-03T10:00:00-06:00',
};

describe('IT-102 SPEC-VEN-003 §5.1: aplicar anticipo antes de cobrar', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    usarPestana(anterior);
    limpiar();
  });

  async function leer(ctl: HttpTestingController, f: ComponentFixture<unknown>) {
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOCUMENTO);
    ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(f);
  }

  it('CP-POS-56: sin poder escribir el diario no se aplica el anticipo (DEC-196)', async () => {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      {
        provide: DATOS_SUPERPOSICION,
        useValue: { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' },
      },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AplicarAnticipoDialogo);
    f.detectChanges();
    await leer(ctl, f);
    (f.componentInstance as unknown as { elegir(id: string): void }).elegir('an-1');
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const escribirDeVerdad = Storage.prototype.setItem;
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
      this: Storage,
      k,
      v,
    ) {
      if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
      throw new DOMException('lleno', 'QuotaExceededError');
    });
    (el.querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(f);
    espia.mockRestore();
    ctl.expectNone(`${VEN}/anticipos/an-1/aplicar`);
    // Rechazado sin salir, se releen los saldos.
    await leer(ctl, f);
    expect(el.querySelector('[data-error-anticipo]')?.textContent).toContain('No se envió nada');
  });

  it('BR-VEN-012 (T7): aplica lo que cabe con la versión del anticipo y, sin respuesta, repite el mismo envío', async () => {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      {
        provide: DATOS_SUPERPOSICION,
        useValue: { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' },
      },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AplicarAnticipoDialogo);
    f.detectChanges();
    await leer(ctl, f);
    const c = f.componentInstance as unknown as { elegir(id: string): void };
    c.elegir('an-1');
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    (el.querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(f);
    const primero = ctl.expectOne(`${VEN}/anticipos/an-1/aplicar`);
    expect(primero.request.body).toEqual({
      aplicacionId: primero.request.body.aplicacionId,
      documentoId: 'doc-1',
      importe: 300,
      version: 2,
    });
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'), { status: 0 });
    await asentar(f);
    expect((el.querySelector('[data-cobrar-resto]') as HTMLButtonElement).disabled).toBe(true);
    (el.querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await asentar(f);
    const segundo = ctl.expectOne(`${VEN}/anticipos/an-1/aplicar`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual(primero.request.body);
    segundo.flush({
      anticipoId: 'an-1',
      documentoId: 'doc-1',
      aplicado: 300,
      saldoAnticipo: 200,
      saldoPorPagar: 0,
      pagado: true,
      version: 3,
    });
    await leer(ctl, f);
    expect(el.querySelector('[data-aplicado]')).not.toBeNull();
  });

  it('BR-VEN-012 (IT-108): no dice «Se aplicó» con el saldo viejo; si la relectura falla, lo dice', async () => {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      {
        provide: DATOS_SUPERPOSICION,
        useValue: { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' },
      },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AplicarAnticipoDialogo);
    f.detectChanges();
    await leer(ctl, f);
    (f.componentInstance as unknown as { elegir(id: string): void }).elegir('an-1');
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    (el.querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne(`${VEN}/anticipos/an-1/aplicar`).flush({ aplicado: 300 });
    await asentar(f);
    expect(el.querySelector('[data-aplicado]')).toBeNull();
    // IT-110: mientras relee no se ve el saldo anterior ni se ofrece cobrarlo.
    expect(el.querySelector('[data-por-cobrar]')?.textContent?.trim()).toBe('Releyendo…');
    expect(el.querySelector('[data-cobrar-resto]')).toBeNull();
    expect(el.querySelector('[data-aplicar]')).toBeNull();
    ctl.expectOne(`${VEN}/documentos/doc-1`).error(new ProgressEvent('error'), { status: 0 });
    ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(f);
    expect(el.querySelector('[data-aplicado]')?.textContent).toContain('no se pudo releer');
    expect(el.querySelector('[data-por-cobrar]')?.textContent).not.toContain('300');
    expect(el.querySelector('[data-cobrar-resto]')).toBeNull();
    expect(el.querySelector('[data-aplicar]')).toBeNull();
  });

  it('IT-110: sin marca de pestaña, «Consultar» una aplicación anterior explica que falta espacio', async () => {
    const lista = Promise.reject(new Error('QuotaExceededError'));
    lista.catch(() => undefined);
    usarPestana({ ...MIA, lista });
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      {
        provide: DATOS_SUPERPOSICION,
        useValue: { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' },
      },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AplicarAnticipoDialogo);
    f.detectChanges();
    await leer(ctl, f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-sin-pestana]')).toBeNull();
    await (f.componentInstance as unknown as { consultar(): Promise<void> }).consultar();
    await asentar(f);
    expect(el.querySelector('[data-sin-pestana]')?.textContent).toContain('Libere espacio');
  });

  it('BR-VEN-012 (IT-110): con solo la lista fallida habla de la lista, y el saldo releído se ve', async () => {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      {
        provide: DATOS_SUPERPOSICION,
        useValue: { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' },
      },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AplicarAnticipoDialogo);
    f.detectChanges();
    await leer(ctl, f);
    (f.componentInstance as unknown as { elegir(id: string): void }).elegir('an-1');
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    (el.querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne(`${VEN}/anticipos/an-1/aplicar`).flush({ aplicado: 300 });
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush({ ...DOCUMENTO, saldoPorPagar: 120 });
    ctl
      .expectOne((r) => r.url === `${VEN}/anticipos`)
      .error(new ProgressEvent('error'), { status: 0 });
    await asentar(f);
    const aviso = el.querySelector('[data-aplicado]')?.textContent;
    expect(aviso).toContain('no se pudo releer la lista de anticipos');
    expect(el.querySelector('[data-por-cobrar]')?.textContent).toContain('120');
  });
});

/**
 * IT-1059 (DEC-330 punto 6): Cancelar («Dejar pendiente») a la izquierda y «Aplicar anticipo» a la derecha, foco en el
 * importe, Enter aplica solo con el importe capturado y a la vista, Esc cierra sin aplicar. Datos ficticios.
 */
describe('IT-1059 DEC-330 (6): orden, foco, Enter y Esc al aplicar un anticipo', () => {
  const DATOS = { documentoId: 'doc-1', folio: 'VM-000001', clienteId: 'cl-1' };
  const APLICAR = `${VEN}/anticipos/an-1/aplicar`;
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    usarPestana(anterior);
    limpiar();
  });

  async function montar(anticipos: object[] = [ANTICIPO]) {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: DATOS },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AplicarAnticipoDialogo);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOCUMENTO);
    ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina(anticipos));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const elegir = async (id = 'an-1') => {
      (f.componentInstance as unknown as { elegir(id: string): void }).elegir(id);
      await asentar(f);
    };
    // Enter en el formulario: jsdom no simula la tecla; `requestSubmit` es su equivalente.
    const enter = async () => {
      el.querySelector('form')!.requestSubmit();
      await asentar(f);
    };
    return { ctl, f, el, elegir, enter };
  }

  it('A1: con un anticipo elegido el foco queda en «Importe a aplicar» con lo propuesto seleccionado', async () => {
    const { el, elegir } = await montar();
    await elegir();
    const campo = campoPorEtiqueta(el, 'Importe a aplicar')!;
    expect(document.activeElement).toBe(campo);
    expect(campo.value).toBe('300');
    expect([campo.selectionStart, campo.selectionEnd]).toEqual([0, campo.value.length]);
  });

  it('A1: sin anticipo elegido el foco inicial va al selector y, al elegir, pasa al importe', async () => {
    const otro = { ...ANTICIPO, id: 'an-2', folio: 'AN-000002' };
    const { el, elegir } = await montar([ANTICIPO, otro]);
    expect(document.activeElement).toBe(el.querySelector('ui-selector [role="combobox"]'));
    await elegir('an-2');
    expect(document.activeElement).toBe(campoPorEtiqueta(el, 'Importe a aplicar'));
  });

  it('A2: «Dejar pendiente» precede a «Aplicar anticipo», que es el último botón de las acciones y el envío', async () => {
    const { el, elegir } = await montar();
    await elegir();
    const botones = Array.from(el.querySelectorAll<HTMLButtonElement>('.acciones button'));
    const dejar = el.querySelector('[data-dejar]')!;
    const aplicar = el.querySelector<HTMLButtonElement>('[data-aplicar]')!;
    expect(botones.indexOf(dejar as HTMLButtonElement)).toBe(0);
    expect(botones.at(-1)).toBe(aplicar);
    expect(dejar.compareDocumentPosition(aplicar) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(aplicar.type).toBe('submit');
    expect(aplicar.closest('form')).toBe(el.querySelector('form'));
    expect(aplicar.getAttribute('data-variante')).toBe('primario');
    // Un solo primario: mientras hay captura, «Cobrar resto» no lo es.
    expect(el.querySelector('[data-cobrar-resto]')?.getAttribute('data-variante')).toBe(
      'secundario',
    );
  });

  it('A3: Enter con importe válido hace un solo POST con el importe y la aplicación', async () => {
    const { ctl, el, elegir, enter } = await montar();
    await elegir();
    escribir(campoPorEtiqueta(el, 'Importe a aplicar'), '150.50');
    await enter();
    const q = ctl.expectOne(APLICAR);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      aplicacionId: expect.any(String),
      documentoId: 'doc-1',
      importe: 150.5,
      version: 2,
    });
    ctl.expectNone(APLICAR);
  });

  for (const [caso, texto, anticipo] of [
    ['vacío', '', ANTICIPO],
    ['con coma', '1,5', ANTICIPO],
    ['mayor que el saldo del anticipo', '250', { ...ANTICIPO, saldo: 200 }],
  ] as const) {
    it(`A4: Enter con importe ${caso} no escribe`, async () => {
      const { ctl, el, elegir, enter } = await montar([anticipo]);
      await elegir();
      escribir(campoPorEtiqueta(el, 'Importe a aplicar'), texto);
      await enter();
      ctl.expectNone(APLICAR);
      expect(el.querySelector<HTMLButtonElement>('[data-aplicar]')!.disabled).toBe(true);
    });
  }

  it('A5: Enter mientras se releen los saldos (importe no visible) no escribe', async () => {
    const { ctl, f, el, elegir, enter } = await montar();
    await elegir();
    await enter();
    // Rechazado: el diálogo relee y, mientras, el importe capturado sigue en memoria pero no a la vista.
    ctl
      .expectOne(APLICAR)
      .flush({ codigo: 'x', mensaje: 'Rechazo ficticio' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(campoPorEtiqueta(el, 'Importe a aplicar')).toBeNull();
    await enter();
    ctl.expectNone(APLICAR);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOCUMENTO);
    ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
  });

  it('A6: Esc cierra sin resultado y sin POST', async () => {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const cierres: unknown[] = [];
    TestBed.inject(SuperposicionServicio)
      .abrirDialogo(AplicarAnticipoDialogo, { titulo: 'Anticipos para VM-000001', datos: DATOS })
      .cerrado.subscribe((r) => cierres.push(r));
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOCUMENTO);
    ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(f);
    const dialogo = capa().querySelector<HTMLElement>('.ui-dialogo')!;
    (dialogo.querySelector('[data-dejar]') as HTMLElement).focus();
    dialogo.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await asentar(f);
    // Sin resultado: el documento queda pendiente de cobro.
    expect(cierres).toEqual([undefined]);
    expect(capa().querySelector('.ui-dialogo')).toBeNull();
    ctl.expectNone((r) => r.method !== 'GET');
  });

  it('A7: axe limpio con la captura a la vista', async () => {
    const { el, elegir } = await montar();
    await elegir();
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
