#version 330 core
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec3 color;
layout(location=3) in vec2 uv;
uniform mat4 uModel, uState, uTorso, uMood, uLimb;
uniform int uMaterial;
uniform float uArg;
uniform float uKeys[65];
out vec3 P,N,C,Q;
out vec2 U;
out vec2 joinShade;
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
    vec3 cen,axisX,axisY;
    float width,height;
    if(t<.69) {
        float s=t/.69;
        vec3 upper=elbow-root, fore=wrist-elbow;
        vec3 tangent=normalize(normalize(upper)+normalize(fore));
        float span=min(length(upper),length(fore));
        vec3 c1=mix(root+upper*.19+vec3(side*22.,-4.,2.),root+upper*.4,wave);
        vec3 c2=elbow-tangent*(span*.33);
        vec3 c3=elbow+tangent*(span*.33);
        vec3 c4=wrist-front*min(20.,length(fore)*.31);
        float h=s<.5?s*2.:s*2.-1.;
        vec3 A=s<.5?root:elbow;
        vec3 B=s<.5?c1:c3;
        vec3 D=s<.5?elbow:wrist;
        vec3 E=s<.5?c2:c4;
        cen=curve(A,B,E,D,h);
        vec3 dir=normalize((1.-h)*(1.-h)*(B-A)+2.*h*(1.-h)*(E-B)+h*h*(D-E));
        // Parallel transport from the palm keeps the wrist cross-section
        // continuous when the forearm turns upright.
        axisX=normalize(across-dot(across,dir)*(front+dir)/max(.001,1.+dot(front,dir)));
        axisY=normalize(cross(dir,axisX));
        width=18.0+3.9*(1.-smoothstep(.0,.41,s))+.53*exp(-pow(abs((s-.49)/.14),2.))
              -2.5*smoothstep(.55,.96,s);
        height=mix(width,13.8,smoothstep(.72,1.,s));
    } else {
        float s=(t-.69)/.31;
        float bend=min(1.,s*2.);
        float phi=max(0.,s-.5)*PI;
        cen=mix(wrist,palm,bend)+front*((20.5+grip*2.)*sin(phi));
        axisX=across;
        axisY=down;
        float c=cos(phi);
        width=mix(15.5,20.+strike*.4,smoothstep(0.,1.,bend))*c;
        height=mix(13.8,17.,smoothstep(0.,1.,bend))*c;
        // Slightly raised palm pad and a rounder back of the hand.
        vec2 uvPad=vec2(c*cos(a)/.72,(bend+sin(phi)-1.12)/.71);
        float pad=max(0.,1.-dot(uvPad,uvPad));
        cen+=down*(pad*pad*1.4*max(0.,sin(a))*(1.-uLimb[2].w));
    }
    float y=height*sin(a);
    vec3 surface=cen+width*cos(a)*axisX+y*axisY;
    if(t>.67 && y>0.) {
        float contact=smoothstep(.67,.82,t)*uLimb[2].w;
        surface.y=mix(surface.y,min(palm.y+17.*down.y,surface.y+.36),contact*(1.-grip));
    }
    return surface;
}
// Camera orbit for the offscreen inspection pass. The rig still solves in
// its original space, including the two wrist targets and every eyelid.
vec3 orbit(vec3 q){
    vec3 up=vec3(0.,.915315,.402739);
    vec3 depth=vec3(0.,-.402739,.915315);
    float c=uState[2].x,s=uState[2].y,z=dot(q,depth);
    return vec3(c*q.x+s*z,0.,0.)+up*dot(q,up)+depth*(c*z-s*q.x);
}
void main(){
    C=color; Q=position; U=uv;
    joinShade=vec2(0.);
    vec3 p=position,n=normal;
    int m=uMaterial;
    if(m==14) {
        P=armPoint(uv);
        float v=clamp(uv.y,.002,.998);
        vec3 du=armPoint(vec2(uv.x+.002,v))-armPoint(vec2(uv.x-.002,v));
        vec3 dv=armPoint(vec2(uv.x,v+.001))-armPoint(vec2(uv.x,v-.001));
        N=normalize(cross(du,dv));
        float tip=max(0.,uv.y-.845)*PI/.31;
        Q=vec3(cos(uv.x*TAU)*cos(tip),sin(uv.x*TAU),uv.y);
    } else {
        if(m==18||m==19){
            float side=uArg, a=(uv.x-.5)*PI;
            float blink=uMood[1][side<0.?0:1];
            float top=-1.135+.49*uMood[0].z-.13*uState[0].w+side*uMood[0].y*.036;
            float bottom=(side<0.?.689:.717)-.35*uMood[0].z+.196*uState[0].w-.033*uMood[0].y*side;
            float e=m==18?-1.:1.;
            float corner=sin(a);
            float edge=(m==18?top:bottom)-.098*corner*side-.096*abs(corner)*e;
            float seam=.081-.091*corner*side-.125*corner*corner;
            float close=clamp(blink+.41*abs(corner)*blink*(1.-blink),0.,1.);
            float angle=mix(edge,seam-e*.011,close);
            angle=mix(angle,seam-e*.011,smoothstep(.946,1.,abs(corner)));
            angle=mix(angle,e*3.145,uv.y);
            vec3 outward=vec3(sin(a),cos(a)*sin(angle),cos(a)*cos(angle));
            float thick=1.2*smoothstep(.0,.13,uv.y)+.38*smoothstep(.2,.8,uv.y);
            p=outward*(13.04+thick*smoothstep(.0,.45,cos(a)));Q=outward;
            n=normalize(outward-e*vec3(0,cos(angle),-sin(angle))*(1.-smoothstep(.0,.092,uv.y))*.82);
        }
        float jaw=uMood[0].x;
        if(m>=6 && m<=8){
            float k=smoothstep(-2.,34.,p.y);
            float weight=k*(1.-smoothstep(38.,89.,p.y))*smoothstep(-8.,32.,p.z);
            if(m!=6)weight=k*(1.-smoothstep(38.,89.,p.y));
            float cheeks=exp(-pow(abs((p.y-12.)/22.),2.));
            float pull=uMood[0].y*(p.x/45.)+3.3*uMood[0].w*pow(abs(p.x/45.),2.);
            p.y+=jaw*weight-pull*cheeks*smoothstep(-18.,4.,p.z);
            if(m==6)p.y-=1.7*uState[0].z*exp(-dot(vec2(abs(p.x)-38.,p.y+8.),vec2(abs(p.x)-38.,p.y+8.))/270.)*smoothstep(0.,34.,p.z);
            p.z-=.16*jaw*weight;
        }else if(m==10){
            p.y+=jaw*.93;
            p.x+=uMood[0].y*1.4;
            p.z-=jaw*.11;
        }else if(m==11) {
            float k=smoothstep(16.,84.,-p.y);
            p.x+=k*(uArg<0.?-4.:2.)*sin(uState[1].w*2.1+uArg*2.);
            p.z+=k*(8.*uState[0].w+4.6*uMood[2].z+sin(uState[1].w*3.1+uArg)*3.);
        }
        P=(uModel*vec4(p,1.)).xyz;
        N=normalize(transpose(inverse(mat3(uModel)))*n);
        if(m==6) {
            float a=smoothstep(43.,92.,position.y);
            vec3 back=(uTorso*vec4(p,1.)).xyz;
            vec3 delta=back-P;
            P=mix(P,back,a);
            vec3 n1=normalize(transpose(inverse(mat3(uTorso)))*n);
            float hips=smoothstep(102.,155.,position.y);
            back=(uLimb*vec4(p,1.)).xyz;
            P=mix(P,back,hips);
            n1=normalize(mix(n1,transpose(inverse(mat3(uLimb)))*n,hips));
            vec3 ny=normalize(mix(uModel[1].xyz,uTorso[1].xyz,a));
            N=normalize(mix(N,n1,a)-ny*dot(N,delta)*(.022*4.*a*(1.-a)));
        }
        if(m==5){
            U.x=uKeys[int(uv.x)];
            P.y+=U.x*uArg;
        }
        if(m<=5){P.x*=uState[3].w;P.y+=uState[3].z;}
    }
    // Evaluate the same rounded haunch and ankle normals on both meshes.
    // The blend is in bind space so neither the seam nor the soft shadow
    // travels when the chest turns above the planted feet.
    if((m==6||m==12) && Q.y>124.){
        vec3 q=vec3(m==12?Q.x*uArg:Q.x,Q.yz);
        vec3 hip=(q-vec3(0.,122.,-7.))/vec3(53.,44.,54.);
        vec3 leg=vec3((q.x-sign(q.x)*26.8)/22.3,0.,(q.z+4.8)/27.);
        float delta=(length(hip)-1.)*50.-(length(leg)-1.)*25.;
        float w=smoothstep(125.,142.,q.y)*(1.-smoothstep(166.,177.,q.y));
        vec3 rounded=mix(hip*vec3(1.,1.22,1.),leg*vec3(1.21,1.,1.),smoothstep(-12.,12.,delta));
        N=normalize(mix(N,normalize(mat3(uLimb)*rounded),w));
        joinShade=vec2(w,.93-.23*exp(-dot(vec2(q.x,q.y-166.),vec2(q.x,q.y-166.))/394.));
    }
    // Match the shoulder roll to the same thorax on each side of the joint.
    if((m==14 && uv.y<.34) || (m==6 && Q.y>46. && Q.y<128.)){
        vec3 q=(inverse(uTorso)*vec4(P,1.)).xyz;
        float side=sign(q.x),wave=side<0.?uState[3].x:uState[3].y;
        vec3 d=vec3(abs(q.x)-43.,q.y-88.+9.*wave,q.z+9.);
        float w=1.-smoothstep(18.,38.,length(d*vec3(1.,1.06,.86)));
        if(m==6)w*=smoothstep(46.,62.,Q.y);
        if(m==14)w*=1.-smoothstep(.18,.34,uv.y);
        vec3 outward=vec3(q.x*.48,(q.y-92.)*.60,(q.z+9.)*.92);
        vec3 shoulder=normalize(outward+vec3(0.,-6.,9.));
        N=normalize(mix(N,normalize(mat3(uTorso)*shoulder),w));
        joinShade=vec2(w,.964-.048*smoothstep(85.,108.,q.y));
    }
    if(uState[2].z>0.5){
        vec3 pivot=vec3(-16.,56.38,-128.14);
        P=orbit(P-pivot)+pivot;
        N=orbit(N);
    }
    gl_Position=vec4(P.x/256., (P.y+.44*P.z)/256.-1.,(.44*P.y-P.z)/650.,1.);
}
