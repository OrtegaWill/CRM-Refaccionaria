import { getDebugNode } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';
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
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { AnticipoDetalle } from './anticipo-detalle';

const CAUSA = 'Escriba la referencia del reembolso.';
const ETIQUETA = 'Referencia del reembolso (Terminal)';

/** IT-348, U4 (diseno-interfaz §4): «Devolver» apagado por falta de referencia dice por qué. */
describe('IT-348 U4: devolución de anticipo con referencia obligatoria', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('con importe y motivo, el campo vacío dice la causa; al escribirla desaparece y se habilita', async () => {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { anticipoId: 'an-1' } },
      {
        provide: RefSuperposicion,
        useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
      },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AnticipoDetalle);
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([]));
    await asentar(f);
    ctl.expectOne(`${VEN}/anticipos/an-1`).flush({
      id: 'an-1',
      folio: 'AN-000001',
      cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
      importe: 500,
      aplicado: 100,
      devuelto: 0,
      saldo: 400,
      estado: 'vigente',
      moneda: 'MXN',
      version: 2,
      creadoEn: '2026-12-03T10:00:00-06:00',
      aplicaciones: [],
    });
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [
          {
            pagoId: 'pg-1',
            formaPagoId: 'f-2',
            descripcion: 'Terminal',
            importe: 500,
            cambio: 0,
            reembolsado: 0,
            reembolsable: 500,
          },
        ],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([{ id: 'f-2', clave: 'TAR', requiereReferencia: true }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const c = f.componentInstance as unknown as {
      texto: { set(v: string): void };
      motivoId: { set(v: string): void };
    };
    const boton = () => el.querySelector('[data-devolver]') as HTMLButtonElement;
    c.texto.set('100');
    await asentar(f);
    expect(el.textContent).not.toContain(CAUSA);
    c.motivoId.set('mo-1');
    await asentar(f);
    expect(boton().disabled).toBe(true);
    const referencia = campoPorEtiqueta(el, ETIQUETA) as HTMLInputElement;
    expect(referencia.getAttribute('aria-invalid')).toBe('true');
    expect(el.textContent).toContain(CAUSA);
    escribir(referencia, 'AUT123');
    await asentar(f);
    expect(el.textContent).not.toContain(CAUSA);
    expect(boton().disabled).toBe(false);
  });
});

/** IT-1056 (diseno-interfaz §9): una devolución a medias no se pierde sin preguntar; en vuelo no se cierra. */
describe('IT-1056: Esc en el detalle de anticipo con una devolución a medias', () => {
  const esperar = (ms = 20) => new Promise((r) => setTimeout(r, ms));
  const REEMBOLSOS = `${POS}/reembolsos`;
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  async function abrir() {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(AnticipoDetalle, {
      titulo: 'Anticipo AN-000001',
      datos: { anticipoId: 'an-1' },
      ancho: 'amplio',
    });
    const cierres: unknown[] = [];
    ref.cerrado.subscribe((r) => cierres.push(r));
    await esperar();
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ id: 'mo-1', clave: 'M1', descripcion: 'Motivo de prueba' }]));
    await esperar();
    ctl.expectOne(`${VEN}/anticipos/an-1`).flush({
      id: 'an-1',
      folio: 'AN-000001',
      cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
      importe: 500,
      aplicado: 100,
      devuelto: 0,
      saldo: 400,
      estado: 'vigente',
      moneda: 'MXN',
      version: 2,
      creadoEn: '2026-12-03T10:00:00-06:00',
      aplicaciones: [],
    });
    await esperar();
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [
          {
            pagoId: 'pg-1',
            formaPagoId: 'f-1',
            descripcion: 'Efectivo',
            importe: 500,
            cambio: 0,
            reembolsado: 0,
            reembolsable: 500,
          },
        ],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
    await esperar();
    const importe = () => campoPorEtiqueta(capa(), 'Importe a devolver')!;
    const observaciones = () => campoPorEtiqueta(capa(), 'Observaciones')!;
    const componente = () =>
      getDebugNode(capa().querySelector('app-anticipo-detalle'))!.componentInstance as {
        motivoId: { set(v: string): void };
      };
    return { ctl, cierres, importe, observaciones, componente };
  }

  const confirmacion = () => capa().querySelector('[role="alertdialog"]');
  const enConfirmacion = async (texto: string) => {
    Array.from(confirmacion()!.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === texto)!
      .click();
    await esperar();
  };
  const esc = () =>
    capa()
      .querySelector('.ui-dialogo')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
  const equis = () =>
    (capa().querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement).click();
  const cerrar = () =>
    Array.from(capa().querySelectorAll('.acciones button'))
      .find((b) => b.textContent?.trim() === 'Cerrar')!
      .dispatchEvent(new MouseEvent('click', { bubbles: true }));

  it('con importe escrito, Esc, la X y «Cerrar» preguntan y «Cancelar» de la pregunta conserva importe y observaciones', async () => {
    const m = await abrir();
    escribir(m.importe(), '100');
    escribir(m.observaciones(), 'Nota de prueba');
    await esperar();
    for (const camino of [esc, equis, cerrar]) {
      camino();
      await esperar();
      expect(confirmacion()?.textContent).toContain('Captura sin guardar');
      await enConfirmacion('Cancelar');
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toEqual([]);
      expect(m.importe().value).toBe('100');
      expect(m.observaciones().value).toBe('Nota de prueba');
    }
    m.ctl.expectNone((r) => r.method !== 'GET');
  });

  it('confirmar «Salir y descartar» cierra sin escribir nada', async () => {
    const m = await abrir();
    escribir(m.importe(), '100');
    await esperar();
    esc();
    await esperar();
    await enConfirmacion('Salir y descartar');
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toHaveLength(1);
    m.ctl.expectNone((r) => r.method !== 'GET');
  });

  it('solo observaciones también pregunta', async () => {
    const m = await abrir();
    escribir(m.observaciones(), 'Nota de prueba');
    await esperar();
    esc();
    await esperar();
    expect(confirmacion()?.textContent).toContain('Captura sin guardar');
    expect(m.cierres).toEqual([]);
  });

  it('solo el motivo elegido también pregunta', async () => {
    const m = await abrir();
    m.componente().motivoId.set('mo-1');
    await esperar();
    esc();
    await esperar();
    expect(confirmacion()?.textContent).toContain('Captura sin guardar');
    expect(m.cierres).toEqual([]);
  });

  it('sin captura, Esc cierra sin preguntar', async () => {
    const m = await abrir();
    esc();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toHaveLength(1);
  });

  it('con la devolución saliendo, Esc no cierra ni pregunta; registrada, «Cerrar» cierra sin preguntar', async () => {
    const m = await abrir();
    escribir(m.importe(), '100');
    escribir(m.observaciones(), 'Nota de prueba');
    m.componente().motivoId.set('mo-1');
    await esperar();
    (capa().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await esperar();
    const q = m.ctl.expectOne(REEMBOLSOS);
    esc();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([]);
    q.flush({ reembolsado: 100, saldoFavorGenerado: 0 });
    await esperar();
    m.ctl.expectOne(`${VEN}/anticipos/an-1`).flush({
      id: 'an-1',
      folio: 'AN-000001',
      cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
      importe: 500,
      aplicado: 100,
      devuelto: 400,
      saldo: 0,
      estado: 'devuelto',
      moneda: 'MXN',
      version: 3,
      creadoEn: '2026-12-03T10:00:00-06:00',
      aplicaciones: [],
    });
    await esperar();
    expect(capa().textContent).toContain('Se devolvieron');
    cerrar();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toHaveLength(1);
  });
});
