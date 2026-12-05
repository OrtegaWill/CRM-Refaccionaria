import { HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { throwError } from 'rxjs';
import { AnticiposServicio } from '../ventas/anticipos.servicio';
import { CotizacionesServicio } from '../ventas/cotizaciones.servicio';
import { DevolucionesServicio } from '../ventas/devoluciones.servicio';
import { VentasServicio } from '../ventas/ventas.servicio';
import { InventariosServicio } from '../inventarios/inventarios.servicio';
import { PosServicio } from '../pos/pos.servicio';
import { FinanzasServicio } from '../finanzas/finanzas.servicio';
import { ENTORNO } from '../configuracion/entorno';
import type { Entorno } from '../configuracion/entorno';
import { esSinRespuesta } from './envio-congelado';
import { esVencimiento, llamarApi } from './llamar-api';

/** IT-244 H8 (SPEC-POS-001 §5.1, L27): caja y venta esperan 30 s; lo que vence es respuesta perdida, nunca rechazo. */
describe('IT-244 H8: plazo de las peticiones de caja y venta', () => {
  let ctl: HttpTestingController;
  const vistas: (number | undefined)[] = [];
  beforeEach(() => {
    vistas.length = 0;
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(
          withInterceptors([
            (r, sig) => {
              vistas.push(r.timeout);
              return sig(r);
            },
          ]),
        ),
        provideHttpClientTesting(),
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', banderas: {} } as unknown as Entorno },
      ],
    });
    ctl = TestBed.inject(HttpTestingController);
  });

  it('cada servicio de caja y venta manda 30 000 ms, pasando por los interceptores', () => {
    void TestBed.inject(PosServicio).consultarPago('p-1');
    void TestBed.inject(VentasServicio).obtenerDocumento('d-1');
    void TestBed.inject(DevolucionesServicio).pagosReembolsables('d-1');
    void TestBed.inject(CotizacionesServicio).obtener('c-1');
    void TestBed.inject(AnticiposServicio).obtener('a-1');
    // Ciclo 2: los abonos (FIN) llevan el mismo plazo.
    void TestBed.inject(FinanzasServicio).obtenerAbono('ab-1');
    const salieron = ctl.match(() => true);
    const seis = [30000, 30000, 30000, 30000, 30000, 30000];
    expect(salieron.map((q) => q.request.timeout)).toEqual(seis);
    expect(vistas).toEqual(seis);
  });

  it('fuera de caja y venta no cambia: sin plazo', () => {
    void TestBed.inject(InventariosServicio).listarAlmacenes({ pagina: 1, tamano: 10 });
    expect(ctl.match(() => true).map((q) => q.request.timeout)).toEqual([undefined]);
  });

  it('una caída de red sin plazo vencido no es vencimiento', async () => {
    const r = await llamarApi(throwError(() => new HttpErrorResponse({ status: 0 })));
    expect(!r.ok && r.error.clase).toBe('sin-red');
    expect(esVencimiento(r)).toBe(false);
  });

  for (const status of [0, 200, 422]) {
    it(`vencido (estado ${status}) es respuesta perdida, no rechazo`, async () => {
      const r = await llamarApi(
        throwError(
          () =>
            new HttpErrorResponse({ status, error: new DOMException('vencido', 'TimeoutError') }),
        ),
      );
      expect(r.ok).toBe(false);
      expect(!r.ok && r.error.clase).toBe('sin-red');
      expect(!r.ok && r.error.mensaje).toContain('no contestó a tiempo');
      expect(esSinRespuesta(r)).toBe(true);
      // Ciclo 2: se distingue de una caída de red, para que un 404 posterior no se tome como «no registrado».
      expect(!r.ok && r.error.codigo).toBe('cliente.plazo_vencido');
      expect(esVencimiento(r)).toBe(true);
    });
  }
});
