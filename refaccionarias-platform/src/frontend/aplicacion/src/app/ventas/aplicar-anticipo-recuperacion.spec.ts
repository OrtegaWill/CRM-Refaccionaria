import type { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { diarioDeAplicaciones } from '@nucleo/ventas/diario-de-dinero';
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

describe('IT-102 SPEC-VEN-003 §5.1 BR-VEN-012: una aplicación sin confirmar no se aplica dos veces', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    usarPestana(anterior);
    limpiar();
    localStorage.clear();
  });

  const pendientes = () => diarioDeAplicaciones.pendientesDe('ana', Date.now(), () => true);

  /** Envía una aplicación, pierde la respuesta y cierra la pantalla, como al recargar. */
  async function aplicarSinRespuesta() {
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
    pulsarBoton(f, '[data-aplicar]');
    await asentar(f);
    const envio = ctl.expectOne(`${VEN}/anticipos/an-1/aplicar`);
    const aplicacionId = envio.request.body.aplicacionId as string;
    envio.error(new ProgressEvent('error'), { status: 0 });
    await asentar(f);
    f.destroy();
    expect(pendientes()).toHaveLength(1);
    const g = TestBed.createComponent(AplicarAnticipoDialogo);
    g.detectChanges();
    await asentar(g);
    return { ctl, g, el: g.nativeElement as HTMLElement, aplicacionId };
  }
  async function leer(ctl: HttpTestingController, f: ComponentFixture<unknown>) {
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOCUMENTO);
    ctl.expectOne((r) => r.url === `${VEN}/anticipos`).flush(pagina([ANTICIPO]));
    await asentar(f);
  }
  const pulsarBoton = (f: ComponentFixture<unknown>, s: string) =>
    ((f.nativeElement as HTMLElement).querySelector(s) as HTMLButtonElement).click();
  const registrada = (aplicacionId: string) => ({ ...ANTICIPO, aplicaciones: [{ aplicacionId }] });

  it('tras recargar, si el servidor la tiene lo dice, la saca del diario y no la envía otra vez', async () => {
    const m = await aplicarSinRespuesta();
    m.ctl.expectOne(`${VEN}/anticipos/an-1`).flush(registrada(m.aplicacionId));
    await leer(m.ctl, m.g);
    expect(m.el.querySelector('[data-aplicado]')?.textContent).toContain('no se aplicó otra vez');
    m.ctl.expectNone(`${VEN}/anticipos/an-1/aplicar`);
    expect(pendientes()).toEqual([]);
  });

  it('tras recargar sin respuesta del servidor no deja aplicar ni cobrar; al saberse, se libera', async () => {
    const m = await aplicarSinRespuesta();
    m.ctl.expectOne(`${VEN}/anticipos/an-1`).error(new ProgressEvent('error'), { status: 0 });
    await leer(m.ctl, m.g);
    expect(m.el.querySelector('[data-dudosa]')).not.toBeNull();
    (m.g.componentInstance as unknown as { elegir(id: string): void }).elegir('an-1');
    await asentar(m.g);
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    expect((m.el.querySelector('[data-cobrar-resto]') as HTMLButtonElement).disabled).toBe(true);
    expect(pendientes()).toHaveLength(1);
    pulsarBoton(m.g, '[data-consultar-anterior]');
    await asentar(m.g);
    m.ctl.expectOne(`${VEN}/anticipos/an-1`).flush(registrada(m.aplicacionId));
    await leer(m.ctl, m.g);
    expect(m.el.querySelector('[data-dudosa]')).toBeNull();
    expect((m.el.querySelector('[data-cobrar-resto]') as HTMLButtonElement).disabled).toBe(false);
    m.ctl.expectNone(`${VEN}/anticipos/an-1/aplicar`);
    expect(pendientes()).toEqual([]);
  });
});
