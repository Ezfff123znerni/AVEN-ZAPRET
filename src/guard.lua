-- One decision per tracked connection. No addresses or payload are sent to the owner lookup.
local query = assert(io.open("ipc/aven.ask","w+b"))
local answer = assert(io.open("aven.ans","rb"))
query:setvbuf("no")
answer:setvbuf("no")
local sec,nsec=clock_gettime()
local serial=math.floor((sec+nsec)%99999999)
local function now()
    local s,ns=clock_gettime()
    return s+ns/1000000000
end
local function check(proto,port)
    serial=serial%99999999+1
    local token=string.format("%s%05d%08d",proto,port,serial)
    assert(query:seek("set",0))
    assert(query:write(token))
    query:flush()
    local untilTime=now()+0.055
    repeat
        assert(answer:seek("set",0))
        local line=answer:read(15)
        if line and line:sub(1,14)==token then return line:sub(15,15)~="A" end
    until now()>=untilTime
    return true
end
local function excluded(d)
    if not d or not d.dis then return true end
    local state=d.track and d.track.lua_state
    if state and state.aven_skip~=nil then return state.aven_skip end
    local t,u=d.dis.tcp,d.dis.udp
    if not t and not u then return true end
    local p
    if t then p=d.outgoing and t.th_sport or t.th_dport
    else p=d.outgoing and u.uh_sport or u.uh_dport end
    if not p then return true end
    local ok,skip=pcall(check,t and "T" or "U",p)
    skip=not ok or skip
    if state then state.aven_skip=skip end
    return skip
end
local function protect(fn)
    return function(ctx,d,...)
        if excluded(d) then return end
        return fn(ctx,d,...)
    end
end
for _,name in ipairs({AVEN_HANDLERS}) do
    if type(_G[name])=="function" then _G[name]=protect(_G[name]) end
end

