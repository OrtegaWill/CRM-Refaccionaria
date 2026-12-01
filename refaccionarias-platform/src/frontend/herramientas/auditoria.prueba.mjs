import { describe, expect, it } from 'vitest';
import { avisosGraves, evaluar, hoyUtc } from './auditoria.mjs';

const HOY = '2026-11-30';
const aviso = (id, severity = 'high', name = 'paquete-x') => ({
  source: 1,
  name,
  title: 'Aviso de prueba',
  url: `https://github.com/advisories/${id}`,
  severity,
});
const salida = (vulnerabilities = {}) => ({ auditReportVersion: 2, vulnerabilities });
const conAlta = salida({
  'paquete-x': { name: 'paquete-x', severity: 'high', via: [aviso('GHSA-aaaa-bbbb-cccc')] },
});
const exc = (o = {}) => ({
  aviso: 'GHSA-aaaa-bbbb-cccc',
  motivo: 'No se invoca la función afectada',
  caduca: '2026-12-31',
  responsable: 'Ortega',
  ...o,
});
const archivo = (...e) => ({ excepciones: e });

describe('Política de npm audit de producción (IT-009 P4; M-7 de IT-002)', () => {
  it('sin vulnerabilidades pasa', () => {
    expect(evaluar(salida(), archivo(), HOY)).toEqual([]);
  });
  it('una vulnerabilidad alta sin excepción falla', () => {
    const p = evaluar(conAlta, archivo(), HOY);
    expect(p).toHaveLength(1);
    expect(p[0]).toContain('GHSA-aaaa-bbbb-cccc');
  });
  it('una crítica sin excepción falla', () => {
    const s = salida({
      y: { name: 'y', severity: 'critical', via: [aviso('GHSA-1111-2222-3333', 'critical', 'y')] },
    });
    expect(evaluar(s, archivo(), HOY)[0]).toContain('critical');
  });
  it('una moderada no falla', () => {
    const s = salida({
      z: { name: 'z', severity: 'moderate', via: [aviso('GHSA-9999-9999-9999', 'moderate', 'z')] },
    });
    expect(evaluar(s, archivo(), HOY)).toEqual([]);
  });
  it('una excepción vigente cubre el aviso', () => {
    expect(evaluar(conAlta, archivo(exc()), HOY)).toEqual([]);
  });
  it('la excepción vale hasta su fecha de caducidad inclusive', () => {
    expect(evaluar(conAlta, archivo(exc({ caduca: HOY })), HOY)).toEqual([]);
  });
  it('una excepción vencida falla y el aviso queda sin cubrir', () => {
    const p = evaluar(conAlta, archivo(exc({ caduca: '2026-11-29' })), HOY);
    expect(p.some((x) => x.includes('vencida'))).toBe(true);
    expect(p.some((x) => x.includes('sin excepción vigente'))).toBe(true);
  });
  it('una excepción vencida falla aunque ya no haya aviso', () => {
    const p = evaluar(salida(), archivo(exc({ caduca: '2026-01-01' })), HOY);
    expect(p).toHaveLength(1);
    expect(p[0]).toContain('vencida');
  });
  it('una excepción de otro aviso no cubre este', () => {
    expect(evaluar(conAlta, archivo(exc({ aviso: 'GHSA-zzzz-zzzz-zzzz' })), HOY)).toHaveLength(1);
  });
  it.each(['motivo', 'responsable', 'caduca', 'aviso'])(
    'una excepción sin %s es inválida',
    (campo) => {
      expect(evaluar(salida(), archivo(exc({ [campo]: '' })), HOY).length).toBeGreaterThan(0);
    },
  );
  it('una fecha mal escrita es inválida', () => {
    expect(evaluar(salida(), archivo(exc({ caduca: '31/12/2026' })), HOY).length).toBeGreaterThan(
      0,
    );
  });
  it('un aviso grave que llega por una dependencia se reporta una sola vez, en su origen', () => {
    const s = salida({
      'paquete-x': { name: 'paquete-x', severity: 'high', via: [aviso('GHSA-aaaa-bbbb-cccc')] },
      padre: { name: 'padre', severity: 'high', via: ['paquete-x'] },
    });
    expect(avisosGraves(s)).toHaveLength(1);
  });
  it('una salida con error del registro falla en lugar de pasar', () => {
    expect(() => avisosGraves({ error: { code: 'ENOAUDIT', summary: 'sin red' } })).toThrow(
      /sin red/,
    );
  });
  it('una salida en otro formato falla en lugar de pasar', () => {
    expect(() => avisosGraves({ advisories: {} })).toThrow(/formato desconocido/);
  });
  it('la salida real vacía de npm audit pasa', () => {
    expect(
      evaluar({ auditReportVersion: 2, vulnerabilities: {}, metadata: {} }, archivo(), HOY),
    ).toEqual([]);
  });
});

describe('Fecha de caducidad en hora universal (IT-019, NFR-COM-02)', () => {
  it('toma el día en UTC aunque la hora local ya sea el día siguiente o el anterior', () => {
    // 2026-12-01 23:30 en UTC-6 es 2026-12-02 05:30 UTC; 2026-12-02 01:00 en UTC+8 es 2026-12-01 17:00 UTC.
    expect(hoyUtc(new Date('2026-12-01T23:30:00-06:00'))).toBe('2026-12-02');
    expect(hoyUtc(new Date('2026-12-02T01:00:00+08:00'))).toBe('2026-12-01');
  });

  it('una excepción que caduca hoy sigue vigente y la de ayer está vencida', () => {
    const hoy = hoyUtc(new Date('2026-12-01T12:00:00Z'));
    expect(evaluar(conAlta, archivo(exc({ caduca: hoy })), hoy)).toEqual([]);
    expect(evaluar(conAlta, archivo(exc({ caduca: '2026-11-30' })), hoy).join()).toMatch(/vencida/);
  });
});
