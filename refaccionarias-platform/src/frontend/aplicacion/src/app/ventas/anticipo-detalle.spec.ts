import { TestBed } from '@angular/core/testing';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import {
  asentar,
  campoPorEtiqueta,
  configurar,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { AnticipoDetalle } from './anticipo-detalle';

const CAUSA = 'Escribe la referencia del reembolso.';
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
