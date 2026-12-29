#version 330 core
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec3 color;
layout(location=3) in vec2 uv;
uniform mat4 uModel, uState, uTorso, uMood, uLimb;
uniform int uMaterial;
uniform float uArg;
out vec3 P,N,C,Q;
out vec2 U;
const float PI=3.14159265;
const float TAU=6.283185307;
vec3 curve(vec3 a,vec3 b,vec3 c,vec3 d,float t) {
    float s=1.-t;
    return a*s*s*s+3.*s*t*(s*b+t*c)+d*t*t*t;
}
// Continuous upper arm, bent elbow, wrist and mitten. The palm has a
// horizontal contact patch, with a rounder dorsal surface and a padded tip.
vec3 armPoint(vec2 f) {
    float t=clamp(f.y,0.,1.), a=f.x*TAU;
    float side=uArg, grip=uLimb[0].w, wave=uLimb[1].w;
    vec3 root=uLimb[0].xyz, elbow=uLimb[1].xyz, wrist=uLimb[2].xyz;
    vec3 palm=uLimb[3].xyz;
    float strike=uLimb[3].w;
    vec3 across=uModel[0].xyz, down=uModel[1].xyz, front=uModel[2].xyz;
    vec3 dir=normalize(wrist-root);
    vec3 handDir=normalize(palm-wrist);
    vec3 cen,axisX,axisY;
    float width,height;
    if(t<.69) {
        float s=t/.69;
        float d=length(wrist-root);
        vec3 c1=root+vec3(side*30.,.3,9.);
        vec3 c2=elbow-dir*d*.187;
        vec3 c3=elbow+dir*d*.162;
        vec3 c4=wrist-handDir*min(17.,d*.16);
        float h=s<.49?s/.49:(s-.49)/.51;
        vec3 A=s<.49?root:elbow;
        vec3 B=s<.49?c1:c3;
        vec3 D=s<.49?elbow:wrist;
        vec3 E=s<.49?c2:c4;
        cen=curve(A,B,E,D,h);
        vec3 tangent=normalize(curve(A,B,E,D,h+.002)-curve(A,B,E,D,h-.002));
        vec3 ref=normalize(mix(vec3(0,1,.35*wave),down,smoothstep(.37,1.,s)));
        vec3 binormal=cross(ref,tangent);
        if(dot(binormal,binormal)<.0001)binormal=across;
        axisX=normalize(binormal);
        axisY=normalize(cross(tangent,axisX));
        width=18.9+7.25*(1.-smoothstep(0.,.44,s))+1.0*exp(-pow(abs((s-.47)/.15),2.))
              -2.1*smoothstep(.53,.96,s);
        height=width-(width-14.)*smoothstep(.72,1.,s);
    } else {
        float s=(t-.69)/.31;
        float bend=min(1.,s*2.);
        vec3 q=mix(wrist,palm,bend);
        q+=down*1.1*bend*(1.-bend);
        float phi=max(0.,s-.5)*PI;
        cen=q+front*((23.+grip*2.)*sin(phi));
        axisX=across;
        axisY=down;
        float c=cos(phi);
        width=mix(16.8,22.6+strike*.65,smoothstep(0.,.88,bend))*c;
        height=mix(14.,17.,smoothstep(0.,.86,bend))*c;
        if(s>.5) {
            float knuckle=cos(cos(a)*8.3);
            cen+=front*(knuckle*.63*pow(sin(phi),3.)*cos(phi));
        }
    }
    float y=height*sin(a);
    if(t>.69 && y>0.)y=mix(y,min(height,y*1.15),smoothstep(.69,.81,t));
    vec3 surface=cen+width*cos(a)*axisX+y*axisY;
    if(t>.7 && y>0.) {
        float pad=smoothstep(.70,.84,t)*uLimb[2].w;
        surface.y=mix(surface.y,min(palm.y+17.,surface.y+.33),pad);
    }
    return surface;
}
void main(){
    C=color; Q=position; U=uv;
    vec3 p=position,n=normal;
    int m=uMaterial;
    if(m==14) {
        P=armPoint(uv);
        float v=clamp(uv.y,.002,.998);
        vec3 du=armPoint(vec2(uv.x+.002,v))-armPoint(vec2(uv.x-.002,v));
        vec3 dv=armPoint(vec2(uv.x,v+.001))-armPoint(vec2(uv.x,v-.001));
        N=normalize(cross(du,dv));
        Q=vec3(cos(uv.x*TAU),sin(uv.x*TAU),uv.y);
    } else {
        if(m==18||m==19){
            float side=uArg, a=(uv.x-.5)*PI;
            float blink=uMood[1][side<0.?0:1];
            float top=-1.06+.52*uMood[0].z-.15*uState[0].w+side*uMood[0].y*.044;
            float bottom=.481-.32*uMood[0].z+.235*uState[0].w-.062*uMood[0].y*side;
            float e=m==18?-1.:1.;
            float angle=mix(m==18?top:bottom,.105,blink);
            angle-=.125*sin(a)*side+(.09*abs(sin(a))-.035)*e;
            angle=mix(angle,e*2.9,uv.y);
            vec3 outward=vec3(sin(a),cos(a)*sin(angle),cos(a)*cos(angle));
            float thick=1.2*smoothstep(.0,.13,uv.y)+.38*smoothstep(.2,.8,uv.y);
            p=outward*(13.02+thick);Q=outward;
            n=normalize(outward-e*vec3(0,cos(angle),-sin(angle))*(1.-smoothstep(.0,.092,uv.y))*.82);
        }
        float jaw=uMood[0].x;
        if(m>=6 && m<=8){
            float k=smoothstep(-2.,34.,p.y);
            float weight=k*(1.-smoothstep(38.,89.,p.y))*smoothstep(-8.,32.,p.z);
            if(m!=6)weight=k*(1.-smoothstep(38.,89.,p.y));
            p.y+=jaw*weight-uMood[0].y*(p.x/45.)*exp(-pow(abs((p.y-13.)/22.),2.));
            p.z-=.16*jaw*weight;
        }else if(m==10){
            p.y+=jaw*.93;
            p.x+=uMood[0].y*1.4;
            p.z-=jaw*.11;
        }else if(m==11) {
            float k=smoothstep(16.,84.,-p.y);
            p.x+=k*(uArg<0.?-4.:2.)*sin(uState[1].w*2.1+uArg*2.);
            p.z+=k*(6.*uState[0].w+3.6*uMood[2].z);
        }
        P=(uModel*vec4(p,1.)).xyz;
        N=normalize(transpose(inverse(mat3(uModel)))*n);
        if(m==6) {
            float a=smoothstep(45.,98.,position.y);
            vec3 back=(uTorso*vec4(p,1.)).xyz;
            vec3 delta=back-P;
            P=mix(P,back,a);
            vec3 n1=normalize(transpose(inverse(mat3(uTorso)))*n);
            vec3 ny=normalize(mix(uModel[1].xyz,uTorso[1].xyz,a));
            N=normalize(mix(N,n1,a)-ny*dot(N,delta)*(.022*4.*a*(1.-a)));
        }
        if(m<=4)P.x*=.895;
    }
    gl_Position=vec4(P.x/256., (P.y+.44*P.z)/256.-1.,(.44*P.y-P.z)/650.,1.);
}
