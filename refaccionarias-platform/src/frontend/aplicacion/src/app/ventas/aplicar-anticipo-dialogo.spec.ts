import type { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { asentar, configurar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { VEN } from '../../pruebas/ven';
import { AplicarAnticipoDialogo } from './aplicar-anticipo-dialogo';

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
    expect(el.querySelector('[data-sin-pestana]')?.textContent).toContain('Libera espacio');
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
