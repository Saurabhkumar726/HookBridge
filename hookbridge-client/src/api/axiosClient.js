import axios from 'axios';
const client=axios.create({baseURL:import.meta.env.VITE_API_URL||'http://localhost:5080',headers:{'Content-Type':'application/json'}});
client.interceptors.request.use(c=>{const token=localStorage.getItem('accessToken');if(token)c.headers.Authorization=`Bearer ${token}`;return c;});
client.interceptors.response.use(r=>r,async e=>{const original=e.config;if(e.response?.status===401&&!original._retry&&localStorage.getItem('refreshToken')){original._retry=true;try{const {data}=await axios.post(`${client.defaults.baseURL}/api/auth/refresh`,{refreshToken:localStorage.getItem('refreshToken')});localStorage.setItem('accessToken',data.accessToken);localStorage.setItem('refreshToken',data.refreshToken);original.headers.Authorization=`Bearer ${data.accessToken}`;return client(original);}catch{localStorage.clear();window.location.assign('/login');}}return Promise.reject(e);});
export default client;
