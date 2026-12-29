#version 330 core
in vec3 P,N,C,Q;
in vec2 U;
out vec4 dst;
uniform mat4 uState;
uniform int uMaterial;
uniform float uArg;
const vec3 V=vec3(0.,-.40274,.91531);
const vec3 L=vec3(-.446,-.852,.277);
const vec3 peach=vec3(1.,.788,.692);
float square(float t){return t*t;}
float sat(float x){return clamp(x,0.,1.);}
float disc(float x,float r,float feather){return 1.-smoothstep(r-feather,r+feather,x);}
float ao(vec3 d,float s){return exp(-dot(d,d)/(s*s));}
vec3 light(vec3 base,vec3 n,float gloss){
    float sun=smoothstep(-.77,1.125,dot(n,L));
    float edge=pow(1.-sat(dot(n,V)),3.);
    float ground=smoothstep(.12,.94,n.y);
    vec3 shade=mix(vec3(.684,.698,.751),vec3(1.000,.991,.977),sun);
    shade+=ground*vec3(.091,.057,.028)+vec3(.159,.155,.144)*edge;
    float strip=pow(sat(dot(n,normalize(vec3(.78,-.41,-.46)))),5.);
    shade+=strip*vec3(.185,.182,.174);
    vec3 h=normalize(V+L);
    vec3 col=base*shade+vec3(.026*pow(sat(dot(n,h)),10.)+gloss*pow(sat(dot(n,h)),45.));
    return min(col,vec3(.912))+.088*(1.-exp(-max(vec3(0.),col-.912)/.088));
}
vec3 eyeball(vec3 n){
    vec3 q=Q/14.9;
    vec2 center=vec2(-uArg*.097,.015)+uState[0].xy*vec2(.32,.28);
    vec2 uv=q.xy-center;
    float r=length(uv);
    float angle=atan(uv.y,uv.x);
    float radius=.50+.035*uState[0].w;
    float blink=uState[0].z;
    vec3 sclera=light(vec3(.993,.997,1.),n,.04);
    float edge=1.-sqrt(max(0.,1.-q.x*q.x));
    float top=mix(-.71+.68*edge,.18,blink);
    float bottom=mix(.635-.61*edge,.18,blink);
    float opening=min(q.y-top,bottom-q.y);
    vec3 col=light(peach,n,.02);
    float seam=exp(-square(opening/.05));
    col*=1.-seam*.23;
    if(q.z>0. && opening>-.05){
        float band=.1*sin(angle*67.+1.5*sin(angle*11.)+r*22.)+.066*sin(angle*113.-r*12.);
        vec3 iris=mix(vec3(.022,.14,.337),vec3(.045,.66,1.),sat(.59+uv.y*1.12+band));
        iris*=.53+.47*disc(r,radius*.9,.045);
        iris=mix(iris,vec3(.01,.018,.045),disc(r,radius*.615,.029));
        vec3 eye=mix(sclera,iris,disc(r,radius,.025));
        eye*=.76+.24*smoothstep(-.01,.31,opening);
        eye+=vec3(.055,.08,.12)*exp(-square((uv.y+.26)/.165));
        eye+=vec3(1.02)*disc(length(uv-vec2(-.155,-.216)),.116,.026);
        eye+=vec3(.87)*disc(length(uv-vec2(.186,.098)),.045,.019);
        col=mix(col,eye,smoothstep(-.024,.026,opening)*(1.-smoothstep(.94,.996,blink)));
    }
    return col;
}
void main(){
    vec3 n=normalize(N);
    int m=uMaterial;
    if(m==3) {
        vec2 v=U*2.-1.;
        float a=uArg*pow(sat(1.-dot(v,v)),2.35);
        dst=vec4(C*a,a);
        return;
    }
    if(m==2||m==17){dst=vec4(C,1.);return;}
    vec3 base=C;
    float occlusion=1.;
    vec3 add=vec3(0.);
    if(m==6) {
        float y=(Q.y-18.+6.8*square(Q.x/44.7))/26.;
        float x=Q.x/(48.*(1.-.1*y));
        if(Q.z>0. && pow(abs(x),2.817)+pow(abs(y),2.649)<1.)discard;
        vec3 side=vec3(abs(Q.x),Q.yz);
        float socket=ao(side-vec3(38.,-18.,45.),16.8);
        float root=ao(side-vec3(24.,-60.,-4.),25.);
        occlusion-=.55*socket+.135*root;
        base=mix(base,vec3(1.,.765,.69),.1*ao(side-vec3(42.,-7.,40.),18.));
    }
    if(m==7){
        base=mix(vec3(.87,.533,.48),peach,smoothstep(.01,.48,U.y));
        base=mix(base,vec3(1.,.97,.95),smoothstep(.88,1.,U.y)*.58);
        occlusion*=.90+.10*smoothstep(0.,.31,U.y);
        occlusion-=.41*ao(vec3(abs(Q.x),Q.yz)-vec3(38.,-17.,42.),16.);
    }
    if(m==8){
        float shade=smoothstep(-3.,33.,Q.y);
        vec3 cavity=mix(vec3(.096,.025,.036),vec3(.285,.052,.069),shade);
        cavity+=vec3(.116,.048,.045)*exp(-U.y*17.);
        dst=vec4(cavity,1.);return;
    }
    if(m==9)occlusion=.61+.45*smoothstep(-1.,10.,Q.y);
    if(m==10){
        base*=.86+.14*smoothstep(-8.,0.,Q.y);
        occlusion-=.18*exp(-square(Q.x/3.1))*smoothstep(0.,8.,-Q.y);
    }
    if(m==11){
        float k=(Q.y+37.)/52.;
        float r=length(vec2(Q.x/(21.5-5.9*k),k+.045));
        float d=disc(r,.758,.037)*disc(-cos(U.x*6.2831853),-.08,.045);
        base=mix(base,mix(vec3(1.,.808,.737),vec3(.937,.596,.52),smoothstep(.1,.78,-k)),d);
        occlusion*=1.-.13*d*smoothstep(.48,.75,r)-.18*smoothstep(-10.,16.,Q.y);
    }
    if(m==12){
        float belly=length(vec2(Q.x/(33.+Q.y*.04),(Q.y-8.)/47.));
        base=mix(base,vec3(1.,.794,.704),disc(belly,1.,.03)*step(0.,Q.z));
        occlusion-=.4*ao(Q-vec3(0.,-48.,35.),39.);
        occlusion-=.17*ao(vec3(abs(Q.x),Q.yz)-vec3(43.,-12.,32.),22.);
    }
    if(m==13){dst=vec4(eyeball(n),1.);return;}
    if(m==14){
        occlusion-=.25*(1.-smoothstep(.0,.36,U.y))+.093*smoothstep(.84,1.,U.y);
    }
    if(m==15){
        float padRadius=length(vec2(Q.x/13.,Q.z/14.));
        base=mix(base,peach,disc(padRadius,1.,.1)*smoothstep(7.,12.,Q.y));
        occlusion-=.20*ao(vec3(Q.x*uArg,Q.yz)-vec3(-18.,2.,5.),10.);
    }
    if(m==4){
        base=mix(base,vec3(1.,.39,.102),uArg);
        add+=uArg*vec3(.28,.13,.035);
    }
    vec3 c=light(base,n,m==1?.19:m==9?.1:.018)*occlusion+add;
    if(m>=5 && m!=9 && m!=10) {
        c-=vec3(.023,.015,.008)*smoothstep(324.,356.,P.y);
        c+=vec3(.045,.019,.008)*sat(n.y)*smoothstep(300.,355.,P.y);
    }
    dst=vec4(c,1.);
}
