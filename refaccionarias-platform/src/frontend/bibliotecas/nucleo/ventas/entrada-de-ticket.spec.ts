import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CapturaServicio } from '../captura/captura.servicio';
import { SesionServicio } from '../sesion/sesion.servicio';
import { EntradaDeTicket } from './entrada-de-ticket';

const A = { conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno' };
const B = { conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Concepto de prueba dos' };
const X = { tipo: 'prueba.tipo', id: 'id-1', texto: 'Contexto de prueba uno' };
const Y = { tipo: 'prueba.tipo', id: 'id-2', texto: 'Contexto de prueba dos' };

function montar() {
  const sesion = { estado: signal('activa'), usuario: signal<string | null>('ana') };
  TestBed.configureTestingModule({ providers: [{ provide: SesionServicio, useValue: sesion }] });
  const entrada = TestBed.inject(EntradaDeTicket);
  return { sesion, entrada, captura: TestBed.inject(CapturaServicio) };
}

describe('Entrada de ticket (IT-208; SPEC-VEN-002 §14.5)', () => {
  it('reúne conceptos y a lo sumo un contexto; el cierre de sesión sabe que hay algo', () => {
    const m = montar();
    expect(m.captura.hay()).toBe(false);
    m.entrada.agregar(A, X);
    m.entrada.agregar(B, null);
    expect(m.entrada.lineas()).toEqual([A, B]);
    expect(m.entrada.contexto()).toEqual(X);
    expect(m.captura.hay()).toBe(true);
    m.entrada.vaciar();
    expect(m.captura.hay()).toBe(false);
  });

  it('un contexto distinto no reemplaza al que hay si no se pide', () => {
    const m = montar();
    m.entrada.agregar(A, X);
    expect(m.entrada.agregar(B, Y)).toBe(false);
    expect(m.entrada.lineas()).toEqual([A]);
    expect(m.entrada.contexto()).toEqual(X);
    expect(m.entrada.agregar(B, Y, true)).toBe(true);
    expect(m.entrada.lineas()).toEqual([A, B]);
    expect(m.entrada.contexto()).toEqual(Y);
  });

  it.each([
    ['sale la sesión', 'sin-sesion', null],
    ['entra otra persona', 'activa', 'beto'],
  ])('se borra cuando %s y no vuelve con la misma persona', (_c, estado, usuario) => {
    const m = montar();
    m.entrada.agregar(A, X);
    m.sesion.estado.set(estado);
    m.sesion.usuario.set(usuario);
    expect(m.entrada.hay()).toBe(false);
    expect(m.entrada.contexto()).toBeNull();
    TestBed.tick();
    m.sesion.estado.set('activa');
    m.sesion.usuario.set('ana');
    expect(m.entrada.hay()).toBe(false);
  });

  it('con la sesión bloqueada o por reautenticar la misma persona la conserva', () => {
    const m = montar();
    m.entrada.agregar(A, X);
    for (const estado of ['bloqueada', 'reautenticacion', 'activa']) {
      m.sesion.estado.set(estado);
      TestBed.tick();
      expect(m.entrada.lineas()).toEqual([A]);
    }
  });
});
